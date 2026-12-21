using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace SillyMIDI.Behaviors;

/// <summary>
/// Attached behavior that saves and restores scroll offsets per page DataContext
/// so back/forward navigation and tab switches return to the previous scroll position.
/// Supports both <see cref="ScrollViewer"/> and <see cref="ListBox"/> controls.
/// </summary>
public static class ScrollPositionBehavior
{
    private const string DefaultKey = "default";

    public static readonly AttachedProperty<bool> RememberPositionProperty =
        AvaloniaProperty.RegisterAttached<Control, bool>("RememberPosition", typeof(ScrollPositionBehavior), defaultValue: false);

    public static readonly AttachedProperty<string?> KeyProperty =
        AvaloniaProperty.RegisterAttached<Control, string?>("Key", typeof(ScrollPositionBehavior));

    private static readonly ConditionalWeakTable<object, Dictionary<string, Vector>> SavedOffsets = new();
    private static readonly ConditionalWeakTable<Control, ScrollPositionAttachment> Attachments = new();

    static ScrollPositionBehavior()
    {
        RememberPositionProperty.Changed.AddClassHandler<Control>(OnRememberPositionChanged);
    }

    public static bool GetRememberPosition(Control element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return element.GetValue(RememberPositionProperty);
    }

    public static void SetRememberPosition(Control element, bool value)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(RememberPositionProperty, value);
    }

    public static string? GetKey(Control element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return element.GetValue(KeyProperty);
    }

    public static void SetKey(Control element, string? value)
    {
        ArgumentNullException.ThrowIfNull(element);
        element.SetValue(KeyProperty, value);
    }

    /// <summary>
    /// Clears the saved scroll offset(s) for a given page ViewModel.
    /// </summary>
    public static void ResetOffset(object owner, string? key = null)
    {
        ArgumentNullException.ThrowIfNull(owner);
        if (!SavedOffsets.TryGetValue(owner, out var map))
        {
            return;
        }

        if (key is null)
        {
            map.Clear();
        }
        else
        {
            map.Remove(NormalizeKey(key));
        }
    }

    /// <summary>
    /// Gets the saved offset for a given owner and optional key, if any.
    /// </summary>
    public static Vector? GetSavedOffset(object owner, string? key = null)
    {
        ArgumentNullException.ThrowIfNull(owner);
        if (SavedOffsets.TryGetValue(owner, out var map) &&
            map.TryGetValue(NormalizeKey(key), out var offset))
        {
            return offset;
        }

        return null;
    }

    internal static void SaveOffset(object owner, string? key, Vector offset)
    {
        var map = SavedOffsets.GetValue(owner, static _ => new Dictionary<string, Vector>(StringComparer.Ordinal));
        map[NormalizeKey(key)] = offset;
    }

    private static string NormalizeKey(string? key)
        => string.IsNullOrEmpty(key) ? DefaultKey : key;

    private static void OnRememberPositionChanged(Control control, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.NewValue is true)
        {
            if (!Attachments.TryGetValue(control, out var attachment))
            {
                attachment = new ScrollPositionAttachment(control);
                Attachments.Add(control, attachment);
            }
        }
        else if (Attachments.TryGetValue(control, out var existing))
        {
            existing.Detach();
            Attachments.Remove(control);
        }
    }

    private sealed class ScrollPositionAttachment
    {
        private readonly Control _control;
        private ScrollViewer? _scrollViewer;
        private object? _owner;
        private bool _isRestoring;
        private bool _restorePending;
        private Vector? _deferredTarget;
        private bool _attached;

        public ScrollPositionAttachment(Control control)
        {
            _control = control;
            _owner = control.DataContext;

            _control.AttachedToVisualTree += OnAttachedToVisualTree;
            _control.DetachedFromVisualTree += OnDetachedFromVisualTree;
            _control.Loaded += OnLoaded;
            _control.DataContextChanged += OnDataContextChanged;

            if (_control is TemplatedControl templated)
            {
                templated.TemplateApplied += OnTemplateApplied;
            }

            if (_control.IsAttachedToVisualTree())
            {
                AttachScrollViewer();
            }
        }

        public void Detach()
        {
            CaptureCurrentOffset();
            DetachScrollViewer();

            _control.AttachedToVisualTree -= OnAttachedToVisualTree;
            _control.DetachedFromVisualTree -= OnDetachedFromVisualTree;
            _control.Loaded -= OnLoaded;
            _control.DataContextChanged -= OnDataContextChanged;

            if (_control is TemplatedControl templated)
            {
                templated.TemplateApplied -= OnTemplateApplied;
            }
        }

        private string Key => ScrollPositionBehavior.GetKey(_control) ?? DefaultKey;

        private void OnAttachedToVisualTree(object? sender, VisualTreeAttachmentEventArgs e)
        {
            _owner = _control.DataContext;
            AttachScrollViewer();
        }

        private void OnLoaded(object? sender, Avalonia.Interactivity.RoutedEventArgs e)
        {
            _owner = _control.DataContext;
            AttachScrollViewer();
        }

        private void OnTemplateApplied(object? sender, TemplateAppliedEventArgs e)
        {
            AttachScrollViewer();
        }

        private void OnDetachedFromVisualTree(object? sender, VisualTreeAttachmentEventArgs e)
        {
            CaptureCurrentOffset();
            DetachScrollViewer();
            _attached = false;
        }

        private void OnDataContextChanged(object? sender, EventArgs e)
        {
            if (_owner is not null && !ReferenceEquals(_owner, _control.DataContext))
            {
                CaptureCurrentOffset();
            }

            _owner = _control.DataContext;
            _deferredTarget = null;
            if (_scrollViewer is not null)
            {
                ScheduleRestore();
            }
        }

        private void AttachScrollViewer()
        {
            var resolved = _control as ScrollViewer ?? _control.FindDescendantOfType<ScrollViewer>();
            if (resolved is null)
            {
                return;
            }

            if (!ReferenceEquals(_scrollViewer, resolved))
            {
                DetachScrollViewer();
                _scrollViewer = resolved;
                _scrollViewer.ScrollChanged += OnScrollChanged;
            }

            if (!_attached)
            {
                _attached = true;
                ScheduleRestore();
            }
        }

        private void DetachScrollViewer()
        {
            if (_scrollViewer is not null)
            {
                _scrollViewer.ScrollChanged -= OnScrollChanged;
                _scrollViewer = null;
            }

            _deferredTarget = null;
            _restorePending = false;
        }

        private void CaptureCurrentOffset()
        {
            if (_isRestoring || _restorePending || _owner is null || _scrollViewer is null)
            {
                return;
            }

            // Don't overwrite a valid saved offset with (0,0) when the control has no content yet.
            var offset = _scrollViewer.Offset;
            if (offset == default && _scrollViewer.Extent.Height <= 0 && _scrollViewer.Extent.Width <= 0)
            {
                return;
            }

            SaveOffset(_owner, Key, offset);
        }

        private void ScheduleRestore()
        {
            if (_owner is null || _scrollViewer is null)
            {
                return;
            }

            var saved = GetSavedOffset(_owner, Key);
            if (saved is not { } target || target == default)
            {
                _restorePending = false;
                _deferredTarget = null;
                return;
            }

            _restorePending = true;
            _deferredTarget = target;

            var expectedOwner = _owner;
            Dispatcher.UIThread.Post(() =>
            {
                if (!ReferenceEquals(_owner, expectedOwner) || _scrollViewer is null)
                {
                    _restorePending = false;
                    return;
                }

                TryApplyRestore(target);
            }, DispatcherPriority.Loaded);
        }

        private void TryApplyRestore(Vector target)
        {
            if (_scrollViewer is null)
            {
                _restorePending = false;
                _deferredTarget = null;
                return;
            }

            var maxY = Math.Max(0, _scrollViewer.Extent.Height - _scrollViewer.Viewport.Height);
            var maxX = Math.Max(0, _scrollViewer.Extent.Width - _scrollViewer.Viewport.Width);

            var clamped = new Vector(
                Math.Clamp(target.X, 0, maxX),
                Math.Clamp(target.Y, 0, maxY));

            _isRestoring = true;
            try
            {
                _scrollViewer.Offset = clamped;
            }
            finally
            {
                _isRestoring = false;
            }

            var reachedY = target.Y <= maxY + 1.0;
            var reachedX = target.X <= maxX + 1.0;
            if (reachedX && reachedY)
            {
                _restorePending = false;
                _deferredTarget = null;
            }
            else
            {
                // Keep waiting for layout/virtualized rows to expand Extent.
                _restorePending = false;
                _deferredTarget = target;
            }
        }

        private void OnScrollChanged(object? sender, ScrollChangedEventArgs e)
        {
            if (_isRestoring || _restorePending || _scrollViewer is null || _owner is null)
            {
                return;
            }

            if (_deferredTarget is { } pending)
            {
                // If the user explicitly scrolled while waiting for extent to grow, respect their scroll.
                if (Math.Abs(e.OffsetDelta.Y) > 0.5 || Math.Abs(e.OffsetDelta.X) > 0.5)
                {
                    _deferredTarget = null;
                    CaptureCurrentOffset();
                    return;
                }

                if (e.ExtentDelta.Y > 0 || e.ExtentDelta.X > 0)
                {
                    TryApplyRestore(pending);
                }

                return;
            }

            CaptureCurrentOffset();
        }
    }
}
