using System;
using System.Collections.Generic;
using NUnit.Framework;
using Xiaosu.Platform;

namespace Xiaosu.Tests
{
    public sealed class DesktopWindowTests
    {
        [Test]
        public void TopEdgeCandidateRequiresOverlapAndTolerance()
        {
            var window = new WindowInfo
            {
                Hwnd = new System.IntPtr(1),
                ProcessId = 42,
                ClassName = "Notepad",
                Rect = new WindowRect { Left = 100, Top = 100, Right = 500, Bottom = 500 },
                IsVisible = true
            };

            Assert.That(DesktopWindowGeometry.IsTopEdgeCandidate(window, 300, 110, 24), Is.True);
            Assert.That(DesktopWindowGeometry.IsTopEdgeCandidate(window, 50, 110, 24), Is.False);
            Assert.That(DesktopWindowGeometry.IsTopEdgeCandidate(window, 300, 200, 24), Is.False);

            window.IsMinimized = true;
            Assert.That(DesktopWindowGeometry.IsTopEdgeCandidate(window, 300, 110, 24), Is.False);
        }

        [Test]
        public void AnchorIsClampedToTargetWidth()
        {
            Assert.That(DesktopWindowGeometry.ClampAnchor(-5, 600), Is.EqualTo(0));
            Assert.That(DesktopWindowGeometry.ClampAnchor(250, 600), Is.EqualTo(250));
            Assert.That(DesktopWindowGeometry.ClampAnchor(900, 600), Is.EqualTo(600));
        }

        [Test]
        public void FollowPositionUsesAnchorAndOffsets()
        {
            var target = new WindowRect { Left = 100, Top = 100, Right = 600, Bottom = 500 };
            WindowPoint point = DesktopWindowGeometry.ComputeFollowPosition(target, 250, 100, 75);
            Assert.That(point.X, Is.EqualTo(250));
            Assert.That(point.Y, Is.EqualTo(25));
        }

        [Test]
        public void FallEndLandsOnWorkAreaBottom()
        {
            var window = new WindowRect { Left = 800, Top = 200, Right = 1000, Bottom = 400 };
            var work = new WindowRect { Left = 0, Top = 0, Right = 1920, Bottom = 1040 };
            WindowPoint end = DesktopWindowGeometry.ComputeFallEnd(window, work, 75);
            Assert.That(end.X, Is.EqualTo(800));
            Assert.That(end.Y, Is.EqualTo(965));

            var offRight = new WindowRect { Left = 1800, Top = 200, Right = 2000, Bottom = 400 };
            WindowPoint clamped = DesktopWindowGeometry.ComputeFallEnd(offRight, work, 75);
            Assert.That(clamped.X, Is.EqualTo(1720));
        }

        [Test]
        public void HitRadiusMatchesHalfHeightDisc()
        {
            Assert.That(DesktopWindowGeometry.ComputeHitRadius(250, 250, 0.25f), Is.EqualTo(64));
            Assert.That(DesktopWindowGeometry.ComputeHitRadius(100, 300, 0.25f), Is.EqualTo(50));
            Assert.That(DesktopWindowGeometry.PetDiscBottomOffset(250, 0.25f), Is.EqualTo(188));
        }

        [Test]
        public void OcclusionUsesHigherWindowRects()
        {
            var higher = new List<WindowRect>
            {
                new WindowRect { Left = 0, Top = 0, Right = 100, Bottom = 100 }
            };

            Assert.That(DesktopWindowGeometry.IsOccluded(higher, new WindowPoint(50, 50)), Is.True);
            Assert.That(DesktopWindowGeometry.IsOccluded(higher, new WindowPoint(100, 50)), Is.False);
            Assert.That(DesktopWindowGeometry.IsOccluded(new List<WindowRect>(), new WindowPoint(50, 50)), Is.False);
            Assert.That(DesktopWindowGeometry.IsOccluded(null, new WindowPoint(50, 50)), Is.False);
        }

        [Test]
        public void SettingsValidationClampsOutOfRangeValues()
        {
            var settings = new DesktopWindowSettings
            {
                WindowSizeDip = 10,
                InitialMarginDip = -5,
                HitRadiusRatio = 0.9f,
                AttachToleranceDip = -1,
                ClickMaxMoveDip = 0f,
                ClickMaxMilliseconds = 1,
                FallDurationSeconds = 5f,
                TargetMinWidthDip = 0,
                TargetMinHeightDip = 0,
                WindowClassName = ""
            };

            settings.Validate();

            Assert.That(settings.WindowSizeDip, Is.EqualTo(64));
            Assert.That(settings.InitialMarginDip, Is.EqualTo(0));
            Assert.That(settings.HitRadiusRatio, Is.EqualTo(0.5f));
            Assert.That(settings.AttachToleranceDip, Is.EqualTo(0));
            Assert.That(settings.ClickMaxMoveDip, Is.EqualTo(1f));
            Assert.That(settings.ClickMaxMilliseconds, Is.EqualTo(50));
            Assert.That(settings.FallDurationSeconds, Is.EqualTo(2f));
            Assert.That(settings.TargetMinWidthDip, Is.EqualTo(1));
            Assert.That(settings.TargetMinHeightDip, Is.EqualTo(1));
            Assert.That(settings.WindowClassName, Is.EqualTo("UnityWndClass"));
        }

        [Test]
        public void AttachSnapsPetDiscToTargetTopEdge()
        {
            var harness = new AttachmentHarness();
            harness.Attach();

            Assert.That(harness.Controller.IsAttached, Is.True);
            Assert.That(harness.Window.Moves.Count, Is.EqualTo(1));
            Assert.That(harness.Window.Moves[0].X, Is.EqualTo(200));
            Assert.That(harness.Window.Moves[0].Y, Is.EqualTo(-50));
            Assert.That(harness.Events[0].Type, Is.EqualTo(DesktopWindowEventType.Attached));
        }

        [Test]
        public void DragStartDetachesFromTarget()
        {
            var harness = new AttachmentHarness();
            harness.Attach();

            harness.Controller.OnDragStarted();

            Assert.That(harness.Controller.IsAttached, Is.False);
            Assert.That(harness.Events[harness.Events.Count - 1].Type,
                Is.EqualTo(DesktopWindowEventType.Detached));
        }

        [Test]
        public void AttachedPetFollowsTargetMovement()
        {
            var harness = new AttachmentHarness();
            harness.Attach();

            harness.Tracker.Target.Rect = new WindowRect
            {
                Left = 100,
                Top = 150,
                Right = 900,
                Bottom = 650
            };
            harness.Controller.Tick(0.016f);

            Assert.That(harness.Controller.IsAttached, Is.True);
            WindowPoint last = harness.Window.Moves[harness.Window.Moves.Count - 1];
            Assert.That(last.X, Is.EqualTo(300));
            Assert.That(last.Y, Is.EqualTo(0));
        }

        [Test]
        public void AttachedPetRealignsAfterDpiResizesItsClientArea()
        {
            var harness = new AttachmentHarness();
            harness.Attach();
            harness.Tracker.Target.Rect = new WindowRect
            {
                Left = 2200, Top = 470, Right = 2900, Bottom = 820
            };
            harness.Controller.Tick(0.016f);

            // Moving across monitors can resize the pet after the target has stopped moving.
            harness.Window.ClientRect = new WindowRect { Right = 300, Bottom = 300 };
            harness.Window.WindowRect.Right = harness.Window.WindowRect.Left + 300;
            harness.Window.WindowRect.Bottom = harness.Window.WindowRect.Top + 300;
            harness.Controller.Tick(0.016f);

            Assert.That(harness.Controller.IsAttached, Is.True);
            Assert.That(harness.Window.ClientOrigin.X + 150, Is.EqualTo(2500));
            Assert.That(harness.Window.ClientOrigin.Y + 225, Is.EqualTo(470));

            int moveCount = harness.Window.Moves.Count;
            harness.Controller.Tick(0.016f);
            Assert.That(harness.Window.Moves.Count, Is.EqualTo(moveCount));
        }

        [Test]
        public void LostTargetFallsBackToWorkAreaBottom()
        {
            var harness = new AttachmentHarness();
            harness.Attach();

            harness.Tracker.TargetAlive = false;
            harness.Controller.Tick(0.016f);

            Assert.That(harness.Controller.IsAttached, Is.False);
            Assert.That(harness.Events[harness.Events.Count - 1].Type,
                Is.EqualTo(DesktopWindowEventType.FallStarted));

            harness.Controller.Tick(1f);

            Assert.That(harness.Events[harness.Events.Count - 1].Type,
                Is.EqualTo(DesktopWindowEventType.FallCompleted));
            Assert.That(harness.Window.ClientOrigin.Y + 150, Is.EqualTo(harness.Tracker.WorkArea.Bottom));
        }

        [Test]
        public void MissingTargetLeavesPetFree()
        {
            var harness = new AttachmentHarness();
            harness.Tracker.HasTarget = false;

            harness.Controller.OnDragEnded();

            Assert.That(harness.Controller.IsAttached, Is.False);
            Assert.That(harness.Events.Count, Is.EqualTo(0));
        }

        private sealed class AttachmentHarness
        {
            public readonly FakeWindow Window = new FakeWindow
            {
                WindowRect = new WindowRect { Left = 1000, Top = 500, Right = 1200, Bottom = 700 },
                ClientRect = new WindowRect { Left = 0, Top = 0, Right = 200, Bottom = 200 },
                ClientOrigin = new WindowPoint(1000, 500)
            };

            public readonly FakeTracker Tracker = new FakeTracker();
            public readonly List<DesktopWindowEvent> Events = new List<DesktopWindowEvent>();
            public readonly AttachmentController Controller;

            public AttachmentHarness()
            {
                Tracker.Target = new WindowInfo
                {
                    Hwnd = new IntPtr(4242),
                    ProcessId = 99,
                    ClassName = "Notepad",
                    Rect = new WindowRect { Left = 0, Top = 100, Right = 800, Bottom = 600 },
                    IsVisible = true
                };
                Tracker.AnchorX = 300;

                Controller = new AttachmentController(Window, Tracker, new DesktopWindowSettings(), Events.Add);
            }

            public void Attach()
            {
                Controller.OnDragEnded();
            }
        }

        private sealed class FakeWindow : IAttachmentWindow
        {
            public WindowRect WindowRect;
            public WindowRect ClientRect;
            public WindowPoint ClientOrigin;
            public readonly List<WindowPoint> Moves = new List<WindowPoint>();

            public bool IsInitialized { get { return true; } }

            public float DpiScale { get { return 1f; } }

            public IntPtr Hwnd { get { return new IntPtr(77); } }

            public bool TryGetWindowRect(out WindowRect rect)
            {
                rect = WindowRect;
                return true;
            }

            public bool TryGetClientRect(out WindowRect rect)
            {
                rect = ClientRect;
                return true;
            }

            public bool TryGetClientOrigin(out WindowPoint origin)
            {
                origin = ClientOrigin;
                return true;
            }

            public void MoveTo(int x, int y)
            {
                Moves.Add(new WindowPoint(x, y));
                ClientOrigin = new WindowPoint(
                    ClientOrigin.X + x - WindowRect.Left,
                    ClientOrigin.Y + y - WindowRect.Top);
                WindowRect = new WindowRect
                {
                    Left = x,
                    Top = y,
                    Right = x + WindowRect.Width,
                    Bottom = y + WindowRect.Height
                };
            }
        }

        private sealed class FakeTracker : IAttachmentTracker
        {
            public WindowInfo Target;
            public int AnchorX;
            public bool HasTarget = true;
            public bool TargetAlive = true;
            public bool TargetZoomed;
            public WindowRect WorkArea = new WindowRect { Left = 0, Top = 0, Right = 1920, Bottom = 1040 };

            public bool TryFindTopEdgeTarget(
                WindowPoint petDiscBottom,
                int tolerancePixels,
                out WindowInfo target,
                out int anchorX)
            {
                target = Target;
                anchorX = AnchorX;
                return HasTarget;
            }

            public bool IsTargetAlive(WindowInfo target)
            {
                return TargetAlive;
            }

            public bool TryGetTargetRect(WindowInfo target, out WindowRect rect)
            {
                rect = Target.Rect;
                return TargetAlive;
            }

            public bool TryGetWorkArea(IntPtr hwnd, out WindowRect work)
            {
                work = WorkArea;
                return true;
            }

            public bool IsTargetZoomed(WindowInfo target)
            {
                return TargetZoomed;
            }
        }
    }
}
