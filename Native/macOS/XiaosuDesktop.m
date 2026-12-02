// XiaosuDesktop: desktop overlay helpers for the Unity macOS player (FUMI-37 prototype).
//
// Responsibilities:
//   * turn the Unity player window into a borderless, transparent, always-on-top overlay
//   * toggle mouse pass-through so only the pet and open panels receive clicks
//   * report the global pointer and button state (works while pass-through is on)
//   * read position and on-screen state of other apps' windows. Titles and contents are never read.
//   * a menu bar item with the companion controls
//   * hand keyboard focus back to the app the user was working in
//
// Coordinates returned to Unity are pixels with the origin at the bottom-left corner of the overlay window.
// Build with Tools/MacPlugin/build.sh. Called from the Unity main thread, which is the AppKit main thread.

#import <Cocoa/Cocoa.h>
#import <QuartzCore/QuartzCore.h>
#import <objc/runtime.h>
#import <unistd.h>

typedef struct
{
    int windowId;
    int processId;
    float x;
    float y;
    float width;
    float height;
} XDWindowInfo;

static NSWindow *gWindow = nil;
static BOOL gClickThrough = NO;
static BOOL gAlwaysOnTop = YES;
static pid_t gPreviousPid = 0;
static NSStatusItem *gStatusItem = nil;
static NSMutableArray<NSNumber *> *gCommands = nil;
static NSMutableDictionary<NSNumber *, NSMenuItem *> *gMenuItems = nil;
static id gWorkspaceObserver = nil;
static id gScreenObserver = nil;
static char gLastError[256] = {0};

@interface XDMenuTarget : NSObject
- (void)menuAction:(id)sender;
@end

@implementation XDMenuTarget
- (void)menuAction:(id)sender
{
    NSMenuItem *item = (NSMenuItem *)sender;
    if (gCommands == nil) gCommands = [NSMutableArray array];
    [gCommands addObject:@(item.tag)];
}
@end

static XDMenuTarget *gMenuTarget = nil;

static void XDSetError(NSString *message)
{
    strlcpy(gLastError, message.UTF8String ? message.UTF8String : "", sizeof(gLastError));
}

static NSScreen *XDPrimaryScreen(void)
{
    NSArray<NSScreen *> *screens = NSScreen.screens;
    return screens.count > 0 ? screens[0] : NSScreen.mainScreen;
}

static NSRect XDOverlayFrame(void)
{
    return gWindow != nil ? gWindow.frame : XDPrimaryScreen().frame;
}

static CGFloat XDScale(void)
{
    if (gWindow != nil) return gWindow.backingScaleFactor;
    NSScreen *screen = XDPrimaryScreen();
    return screen != nil ? screen.backingScaleFactor : 1.0;
}

static NSWindow *XDFindUnityWindow(void)
{
    NSWindow *candidate = NSApp.keyWindow;
    if (candidate == nil) candidate = NSApp.mainWindow;
    if (candidate != nil) return candidate;
    for (NSWindow *window in NSApp.windows)
    {
        if (window.isVisible && window.contentView != nil) return window;
    }
    return NSApp.windows.firstObject;
}

// Makes a BOOL-returning selector answer YES on the object's real class. We patch the class that
// -class reports (Unity's own window/view class) instead of swapping the object's isa, because
// AppKit observes the window with KVO and an isa swap breaks observer removal.
static void XDAnswerYes(id object, SEL selector, BOOL takesArgument)
{
    if (object == nil) return;
    Class cls = [object class];
    NSString *types = [NSString stringWithFormat:@"%s@:%s", @encode(BOOL), takesArgument ? "@" : ""];
    IMP yes = takesArgument
        ? imp_implementationWithBlock(^BOOL(id me, id argument) { return YES; })
        : imp_implementationWithBlock(^BOOL(id me) { return YES; });
    class_replaceMethod(cls, selector, yes, types.UTF8String);
}

static void XDClearLayers(CALayer *layer)
{
    if (layer == nil) return;
    layer.opaque = NO;
    layer.backgroundColor = NSColor.clearColor.CGColor;
    for (CALayer *sublayer in layer.sublayers) XDClearLayers(sublayer);
}

static void XDApplyFrame(void)
{
    if (gWindow == nil) return;
    NSScreen *screen = XDPrimaryScreen();
    if (screen == nil) return;
    if (!NSEqualRects(gWindow.frame, screen.frame)) [gWindow setFrame:screen.frame display:YES];
}

static void XDConvertRect(CGRect bounds, XDWindowInfo *info)
{
    // CGWindow bounds use a top-left origin on the primary display, in points.
    CGFloat primaryHeight = XDPrimaryScreen().frame.size.height;
    NSRect overlay = XDOverlayFrame();
    CGFloat scale = XDScale();
    CGFloat cocoaY = primaryHeight - (bounds.origin.y + bounds.size.height);
    info->x = (float)((bounds.origin.x - overlay.origin.x) * scale);
    info->y = (float)((cocoaY - overlay.origin.y) * scale);
    info->width = (float)(bounds.size.width * scale);
    info->height = (float)(bounds.size.height * scale);
}

static void XDInstallObservers(void)
{
    if (gWorkspaceObserver == nil)
    {
        pid_t me = getpid();
        NSRunningApplication *front = NSWorkspace.sharedWorkspace.frontmostApplication;
        if (front != nil && front.processIdentifier != me) gPreviousPid = front.processIdentifier;
        gWorkspaceObserver = [NSWorkspace.sharedWorkspace.notificationCenter
            addObserverForName:NSWorkspaceDidActivateApplicationNotification
                        object:nil
                         queue:NSOperationQueue.mainQueue
                    usingBlock:^(NSNotification *note) {
                        NSRunningApplication *app = note.userInfo[NSWorkspaceApplicationKey];
                        if (app != nil && app.processIdentifier != me) gPreviousPid = app.processIdentifier;
                    }];
    }
    if (gScreenObserver == nil)
    {
        gScreenObserver = [NSNotificationCenter.defaultCenter
            addObserverForName:NSApplicationDidChangeScreenParametersNotification
                        object:nil
                         queue:NSOperationQueue.mainQueue
                    usingBlock:^(NSNotification *note) {
                        XDApplyFrame();
                    }];
    }
}

// ------------------------------------------------------------------ exported API

int XD_Init(int alwaysOnTop)
{
    @autoreleasepool
    {
        NSWindow *window = XDFindUnityWindow();
        if (window == nil)
        {
            XDSetError(@"Unity window not found");
            return 0;
        }
        gWindow = window;
        gAlwaysOnTop = alwaysOnTop != 0;

        // A borderless window cannot become key by default; the chat input needs keyboard focus.
        XDAnswerYes(window, @selector(canBecomeKeyWindow), NO);
        XDAnswerYes(window, @selector(canBecomeMainWindow), NO);

        window.styleMask = NSWindowStyleMaskBorderless;
        window.opaque = NO;
        window.backgroundColor = NSColor.clearColor;
        window.hasShadow = NO;
        window.collectionBehavior = NSWindowCollectionBehaviorCanJoinAllSpaces |
                                    NSWindowCollectionBehaviorStationary |
                                    NSWindowCollectionBehaviorFullScreenAuxiliary |
                                    NSWindowCollectionBehaviorIgnoresCycle;
        window.level = gAlwaysOnTop ? NSFloatingWindowLevel : NSNormalWindowLevel;

        NSView *view = window.contentView;
        if (view != nil)
        {
            // The first click on the pet or a panel should act immediately, not just activate the app.
            XDAnswerYes(view, @selector(acceptsFirstMouse:), YES);
            view.wantsLayer = YES;
            XDClearLayers(view.layer);
            for (NSView *subview in view.subviews)
            {
                subview.wantsLayer = YES;
                XDClearLayers(subview.layer);
            }
        }

        XDApplyFrame();
        [NSApp setActivationPolicy:NSApplicationActivationPolicyAccessory];
        XDInstallObservers();
        [window orderFrontRegardless];
        return 1;
    }
}

void XD_Shutdown(void)
{
    if (gWorkspaceObserver != nil)
    {
        [NSWorkspace.sharedWorkspace.notificationCenter removeObserver:gWorkspaceObserver];
        gWorkspaceObserver = nil;
    }
    if (gScreenObserver != nil)
    {
        [NSNotificationCenter.defaultCenter removeObserver:gScreenObserver];
        gScreenObserver = nil;
    }
    if (gStatusItem != nil)
    {
        [NSStatusBar.systemStatusBar removeStatusItem:gStatusItem];
        gStatusItem = nil;
    }
    [gCommands removeAllObjects];
    [gMenuItems removeAllObjects];
}

void XD_SetAlwaysOnTop(int enabled)
{
    gAlwaysOnTop = enabled != 0;
    if (gWindow != nil) gWindow.level = gAlwaysOnTop ? NSFloatingWindowLevel : NSNormalWindowLevel;
}

void XD_SetClickThrough(int enabled)
{
    BOOL value = enabled != 0;
    if (gWindow == nil || value == gClickThrough) return;
    gClickThrough = value;
    [gWindow setIgnoresMouseEvents:value];
}

float XD_GetBackingScale(void)
{
    return (float)XDScale();
}

void XD_GetOverlaySize(float *width, float *height)
{
    NSRect frame = XDOverlayFrame();
    CGFloat scale = XDScale();
    if (width != NULL) *width = (float)(frame.size.width * scale);
    if (height != NULL) *height = (float)(frame.size.height * scale);
}

// Usable desktop area of the primary display (excludes menu bar and Dock).
void XD_GetVisibleArea(float *x, float *y, float *width, float *height)
{
    NSScreen *screen = XDPrimaryScreen();
    NSRect visible = screen != nil ? screen.visibleFrame : NSZeroRect;
    NSRect overlay = XDOverlayFrame();
    CGFloat scale = XDScale();
    if (x != NULL) *x = (float)((visible.origin.x - overlay.origin.x) * scale);
    if (y != NULL) *y = (float)((visible.origin.y - overlay.origin.y) * scale);
    if (width != NULL) *width = (float)(visible.size.width * scale);
    if (height != NULL) *height = (float)(visible.size.height * scale);
}

// Returns the pressed mouse buttons bitmask (bit 0 = primary).
int XD_GetPointer(float *x, float *y)
{
    NSPoint location = [NSEvent mouseLocation];
    NSRect overlay = XDOverlayFrame();
    CGFloat scale = XDScale();
    if (x != NULL) *x = (float)((location.x - overlay.origin.x) * scale);
    if (y != NULL) *y = (float)((location.y - overlay.origin.y) * scale);
    return (int)[NSEvent pressedMouseButtons];
}

// Normal-layer windows of other apps currently on screen, front to back.
int XD_ListWindows(XDWindowInfo *buffer, int capacity)
{
    if (buffer == NULL || capacity <= 0) return 0;
    CFArrayRef list = CGWindowListCopyWindowInfo(
        kCGWindowListOptionOnScreenOnly | kCGWindowListExcludeDesktopElements, kCGNullWindowID);
    if (list == NULL) return 0;
    pid_t me = getpid();
    int count = 0;
    CFIndex total = CFArrayGetCount(list);
    for (CFIndex i = 0; i < total && count < capacity; i++)
    {
        NSDictionary *entry = (__bridge NSDictionary *)CFArrayGetValueAtIndex(list, i);
        if ([entry[(id)kCGWindowLayer] intValue] != 0) continue;
        pid_t pid = [entry[(id)kCGWindowOwnerPID] intValue];
        if (pid == me) continue;
        if ([entry[(id)kCGWindowAlpha] doubleValue] <= 0.01) continue;
        CGRect bounds;
        if (!CGRectMakeWithDictionaryRepresentation((__bridge CFDictionaryRef)entry[(id)kCGWindowBounds], &bounds)) continue;
        if (bounds.size.width < 120 || bounds.size.height < 60) continue;
        XDWindowInfo info;
        info.windowId = [entry[(id)kCGWindowNumber] intValue];
        info.processId = pid;
        XDConvertRect(bounds, &info);
        buffer[count++] = info;
    }
    CFRelease(list);
    return count;
}

// 0 = window gone (closed or app quit), 1 = on screen, 2 = exists but off screen (minimized, hidden, other Space).
int XD_QueryWindow(int windowId, XDWindowInfo *info)
{
    CFArrayRef list = CGWindowListCopyWindowInfo(kCGWindowListOptionIncludingWindow, (CGWindowID)windowId);
    if (list == NULL) return 0;
    int state = 0;
    if (CFArrayGetCount(list) > 0)
    {
        NSDictionary *entry = (__bridge NSDictionary *)CFArrayGetValueAtIndex(list, 0);
        BOOL onScreen = [entry[(id)kCGWindowIsOnscreen] boolValue];
        CGRect bounds;
        if (info != NULL && CGRectMakeWithDictionaryRepresentation((__bridge CFDictionaryRef)entry[(id)kCGWindowBounds], &bounds))
        {
            info->windowId = windowId;
            info->processId = [entry[(id)kCGWindowOwnerPID] intValue];
            XDConvertRect(bounds, info);
        }
        state = onScreen ? 1 : 2;
    }
    CFRelease(list);
    if (state == 0)
    {
        // Minimized windows drop out of the single-window query on recent macOS but stay in the full
        // window list; only a window missing from both is treated as closed.
        CFArrayRef all = CGWindowListCopyWindowInfo(kCGWindowListOptionAll, kCGNullWindowID);
        if (all != NULL)
        {
            CFIndex total = CFArrayGetCount(all);
            for (CFIndex i = 0; i < total; i++)
            {
                NSDictionary *entry = (__bridge NSDictionary *)CFArrayGetValueAtIndex(all, i);
                if ([entry[(id)kCGWindowNumber] intValue] == windowId)
                {
                    state = 2;
                    break;
                }
            }
            CFRelease(all);
        }
    }
    return state;
}

// titles: UTF-8, one menu item per line. Item n (1-based) reports command n. A separator precedes the last item.
int XD_GetPreferences(void)
{
    NSString *match = [NSApp.effectiveAppearance bestMatchFromAppearancesWithNames:@[NSAppearanceNameAqua, NSAppearanceNameDarkAqua]];
    return ([match isEqualToString:NSAppearanceNameDarkAqua] ? 1 : 0) |
           (NSWorkspace.sharedWorkspace.accessibilityDisplayShouldReduceMotion ? 2 : 0);
}

void XD_ConfigureMenu(const char *titles)
{
    @autoreleasepool
    {
        if (gMenuTarget == nil) gMenuTarget = [[XDMenuTarget alloc] init];
        if (gMenuItems == nil) gMenuItems = [NSMutableDictionary dictionary];
        if (gCommands == nil) gCommands = [NSMutableArray array];
        if (gStatusItem == nil)
        {
            gStatusItem = [NSStatusBar.systemStatusBar statusItemWithLength:NSVariableStatusItemLength];
            NSImage *image = nil;
            if (@available(macOS 11.0, *))
                image = [NSImage imageWithSystemSymbolName:@"leaf.fill" accessibilityDescription:@"Xiaosu"];
            if (image != nil)
            {
                image.template = YES;
                gStatusItem.button.image = image;
            }
            else
            {
                gStatusItem.button.title = @"苏";
            }
            gStatusItem.button.toolTip = @"晓苏";
        }

        NSString *all = titles != NULL ? [NSString stringWithUTF8String:titles] : @"";
        NSArray<NSString *> *lines = [all componentsSeparatedByString:@"\n"];
        NSMenu *menu = [[NSMenu alloc] initWithTitle:@"Xiaosu"];
        menu.autoenablesItems = NO;
        [gMenuItems removeAllObjects];
        for (NSUInteger i = 0; i < lines.count; i++)
        {
            if (lines[i].length == 0) continue;
            if (i == lines.count - 1 && i > 0) [menu addItem:[NSMenuItem separatorItem]];
            NSMenuItem *item = [[NSMenuItem alloc] initWithTitle:lines[i] action:@selector(menuAction:) keyEquivalent:@""];
            item.target = gMenuTarget;
            item.tag = (NSInteger)(i + 1);
            item.enabled = YES;
            [menu addItem:item];
            gMenuItems[@(i + 1)] = item;
        }
        gStatusItem.menu = menu;
    }
}

int XD_PollCommand(void)
{
    if (gCommands == nil || gCommands.count == 0) return 0;
    int command = gCommands.firstObject.intValue;
    [gCommands removeObjectAtIndex:0];
    return command;
}

void XD_SetMenuTitle(int command, const char *title)
{
    if (title != NULL) gMenuItems[@(command)].title = [NSString stringWithUTF8String:title];
}

void XD_SetMenuChecked(int command, int checked)
{
    NSMenuItem *item = gMenuItems[@(command)];
    if (item != nil) item.state = checked ? NSControlStateValueOn : NSControlStateValueOff;
}

void XD_ActivateSelf(void)
{
#pragma clang diagnostic push
#pragma clang diagnostic ignored "-Wdeprecated-declarations"
    [NSApp activateIgnoringOtherApps:YES];
#pragma clang diagnostic pop
    if (gWindow != nil) [gWindow makeKeyAndOrderFront:nil];
}

// Gives keyboard focus back to the app that was frontmost before the user touched the pet.
void XD_ReturnFocus(void)
{
    if (!NSApp.isActive) return;
    NSRunningApplication *previous = gPreviousPid != 0
        ? [NSRunningApplication runningApplicationWithProcessIdentifier:gPreviousPid]
        : nil;
#pragma clang diagnostic push
#pragma clang diagnostic ignored "-Wdeprecated-declarations"
    if (previous != nil && !previous.terminated && [previous activateWithOptions:0]) return;
#pragma clang diagnostic pop
    [NSApp deactivate];
}

int XD_IsActive(void)
{
    return NSApp.isActive ? 1 : 0;
}

int XD_GetLastError(char *buffer, int capacity)
{
    if (buffer == NULL || capacity <= 0) return 0;
    strlcpy(buffer, gLastError, (size_t)capacity);
    return (int)strlen(buffer);
}
