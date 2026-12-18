using System;

namespace Xiaosu.Platform
{
    /// <summary>
    /// Free / Attached / Falling state machine shared by desktop backends. Talks to the
    /// window and desktop only through <see cref="IAttachmentWindow"/> and
    /// <see cref="IAttachmentTracker"/>, so it is platform-agnostic and unit-testable.
    /// </summary>
    internal sealed class AttachmentController
    {
        private enum State
        {
            Free,
            Attached,
            Falling
        }

        private readonly IAttachmentWindow _window;
        private readonly IAttachmentTracker _tracker;
        private readonly DesktopWindowSettings _settings;
        private readonly Action<DesktopWindowEvent> _raise;

        private State _state = State.Free;
        private WindowInfo _target;
        private int _anchorX;

        private float _fallTime;
        private int _fallStartX;
        private int _fallStartY;
        private int _fallEndX;
        private int _fallEndY;

        public AttachmentController(
            IAttachmentWindow window,
            IAttachmentTracker tracker,
            DesktopWindowSettings settings,
            Action<DesktopWindowEvent> raise)
        {
            _window = window;
            _tracker = tracker;
            _settings = settings ?? new DesktopWindowSettings();
            _raise = raise;
        }

        public bool IsAttached
        {
            get { return _state == State.Attached; }
        }

        public void OnDragStarted()
        {
            if (_state == State.Attached || _state == State.Falling)
            {
                IntPtr detached = _state == State.Attached ? _target.Hwnd : IntPtr.Zero;
                _state = State.Free;
                Raise(DesktopWindowEventType.Detached, "detached by drag", detached);
            }
        }

        public void OnDragEnded()
        {
            if (_state == State.Falling) return;
            TryAttach();
        }

        public void Tick(float deltaTime)
        {
            if (_window == null || !_window.IsInitialized) return;

            if (_state == State.Attached)
            {
                FollowTarget();
            }
            else if (_state == State.Falling)
            {
                TickFall(deltaTime);
            }
        }

        private void TryAttach()
        {
            WindowRect windowRect;
            WindowPoint discBottom;
            if (!TryGetPetDiscBottom(out windowRect, out discBottom))
            {
                return;
            }

            int tolerance = (int)Math.Round(_settings.AttachToleranceDip * _window.DpiScale);

            WindowInfo target;
            int anchorX;
            if (!_tracker.TryFindTopEdgeTarget(discBottom, tolerance, out target, out anchorX))
            {
                _state = State.Free;
                return;
            }

            int deltaX = target.Rect.Left + anchorX - discBottom.X;
            int deltaY = target.Rect.Top - discBottom.Y;
            _window.MoveTo(windowRect.Left + deltaX, windowRect.Top + deltaY);

            _target = target;
            _anchorX = anchorX;
            _state = State.Attached;

            Raise(
                DesktopWindowEventType.Attached,
                string.Format("attached to {0} {1}", target.ClassName, target.ProcessId),
                target.Hwnd);
        }

        private void FollowTarget()
        {
            if (!_tracker.IsTargetAlive(_target))
            {
                StartFall("target gone");
                return;
            }

            WindowRect targetRect;
            if (!_tracker.TryGetTargetRect(_target, out targetRect))
            {
                StartFall("target rect unavailable");
                return;
            }

            WindowRect work;
            if (_tracker.IsTargetZoomed(_target) ||
                !_tracker.TryGetWorkArea(_target.Hwnd, out work) ||
                targetRect.Top <= work.Top + 2)
            {
                StartFall("target reached screen top");
                return;
            }

            // A DPI change can resize or move the pet independently of the target window.
            WindowRect windowRect;
            WindowPoint discBottom;
            if (!TryGetPetDiscBottom(out windowRect, out discBottom)) return;

            _anchorX = DesktopWindowGeometry.ClampAnchor(_anchorX, targetRect.Width);
            WindowPoint position = DesktopWindowGeometry.ComputeFollowPosition(
                targetRect, _anchorX, discBottom.X - windowRect.Left, discBottom.Y - windowRect.Top);

            if (position.X != windowRect.Left || position.Y != windowRect.Top)
            {
                _window.MoveTo(position.X, position.Y);
            }
        }

        private void StartFall(string reason)
        {
            WindowRect windowRect;
            WindowPoint discBottom;
            if (!TryGetPetDiscBottom(out windowRect, out discBottom))
            {
                _state = State.Free;
                return;
            }

            WindowRect work;
            if (!_tracker.TryGetWorkArea(_window.Hwnd, out work))
            {
                _state = State.Free;
                return;
            }

            WindowPoint end = DesktopWindowGeometry.ComputeFallEnd(
                windowRect, work, discBottom.Y - windowRect.Top);

            _fallStartX = windowRect.Left;
            _fallStartY = windowRect.Top;
            _fallEndX = end.X;
            _fallEndY = end.Y;
            _fallTime = 0f;
            _state = State.Falling;

            Raise(DesktopWindowEventType.FallStarted, reason, _target.Hwnd);
        }

        private void TickFall(float deltaTime)
        {
            _fallTime += deltaTime;
            float t = _fallTime / _settings.FallDurationSeconds;
            if (t < 0f) t = 0f;
            if (t > 1f) t = 1f;

            float eased = 1f - (float)Math.Pow(1f - t, 3f);
            int x = (int)Math.Round(_fallStartX + (_fallEndX - _fallStartX) * (double)eased);
            int y = (int)Math.Round(_fallStartY + (_fallEndY - _fallStartY) * (double)eased);
            _window.MoveTo(x, y);

            if (t >= 1f)
            {
                _state = State.Free;
                Raise(DesktopWindowEventType.FallCompleted, "fall complete", IntPtr.Zero);
            }
        }

        private bool TryGetPetDiscBottom(out WindowRect windowRect, out WindowPoint discBottom)
        {
            discBottom = default(WindowPoint);
            WindowRect client;
            WindowPoint clientOrigin;
            if (!_window.TryGetWindowRect(out windowRect) ||
                !_window.TryGetClientRect(out client) ||
                client.Width <= 0 || client.Height <= 0 ||
                !_window.TryGetClientOrigin(out clientOrigin))
            {
                return false;
            }

            discBottom = new WindowPoint(
                clientOrigin.X + client.Width / 2,
                clientOrigin.Y + DesktopWindowGeometry.PetBottomOffsetPixels(
                    client.Height, _window.DpiScale, _settings));
            return true;
        }

        private void Raise(DesktopWindowEventType type, string message, IntPtr target)
        {
            if (_raise == null) return;
            _raise(new DesktopWindowEvent(type, message, target));
        }
    }
}
