using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Metadata;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace LingoCue.App.Views;

/// <summary>
/// One numeric setting on a row: label, slider and number. The number can be dragged sideways (Shift =
/// finer), clicked to type, or stepped with the arrow keys; double-clicking the label restores the
/// default. The slider covers the useful range, the number the full one.
/// </summary>
/// <remarks>
/// <see cref="GestureStartedEvent"/> and <see cref="GestureCompletedEvent"/> bracket a drag, so that the
/// view model can make it one undo step.
/// </remarks>
[TemplatePart(PartHeader, typeof(Control))]
[TemplatePart(PartSlider, typeof(Slider))]
[TemplatePart(PartNumber, typeof(TextBox))]
[TemplatePart(PartReset, typeof(Button))]
[PseudoClasses(":modified", ":scrubbing")]
public sealed class NumberSlider : TemplatedControl
{
    private const string PartHeader = "PART_Header";
    private const string PartSlider = "PART_Slider";
    private const string PartNumber = "PART_Number";
    private const string PartReset = "PART_Reset";

    /// <summary>Pointer travel before a press on the number counts as a drag instead of a click.</summary>
    private const double DragThreshold = 3;

    /// <summary>Pixels of dragging that cover the slider's whole range.</summary>
    private const double PixelsPerRange = 300;

    public static readonly StyledProperty<string?> HeaderProperty = AvaloniaProperty.Register<NumberSlider, string?>(nameof(Header));

    public static readonly StyledProperty<decimal> ValueProperty =
        AvaloniaProperty.Register<NumberSlider, decimal>(nameof(Value), defaultBindingMode: BindingMode.TwoWay);

    public static readonly StyledProperty<decimal> MinimumProperty = AvaloniaProperty.Register<NumberSlider, decimal>(nameof(Minimum));

    public static readonly StyledProperty<decimal> MaximumProperty = AvaloniaProperty.Register<NumberSlider, decimal>(nameof(Maximum), 100);

    public static readonly StyledProperty<decimal?> SliderMinimumProperty = AvaloniaProperty.Register<NumberSlider, decimal?>(nameof(SliderMinimum));

    public static readonly StyledProperty<decimal?> SliderMaximumProperty = AvaloniaProperty.Register<NumberSlider, decimal?>(nameof(SliderMaximum));

    public static readonly StyledProperty<decimal> StepProperty = AvaloniaProperty.Register<NumberSlider, decimal>(nameof(Step), 1);

    public static readonly StyledProperty<decimal?> DefaultValueProperty = AvaloniaProperty.Register<NumberSlider, decimal?>(nameof(DefaultValue));

    public static readonly RoutedEvent<RoutedEventArgs> GestureStartedEvent =
        RoutedEvent.Register<NumberSlider, RoutedEventArgs>("GestureStarted", RoutingStrategies.Bubble);

    public static readonly RoutedEvent<RoutedEventArgs> GestureCompletedEvent =
        RoutedEvent.Register<NumberSlider, RoutedEventArgs>("GestureCompleted", RoutingStrategies.Bubble);

    private Control? _header;
    private Slider? _slider;
    private TextBox? _number;
    private Button? _reset;
    private bool _showing;
    private bool _inGesture;
    private Point? _pressed;
    private decimal _pressedValue;

    public string? Header
    {
        get => GetValue(HeaderProperty);
        set => SetValue(HeaderProperty, value);
    }

    public decimal Value
    {
        get => GetValue(ValueProperty);
        set => SetValue(ValueProperty, value);
    }

    /// <summary>Smallest value that can be typed.</summary>
    public decimal Minimum
    {
        get => GetValue(MinimumProperty);
        set => SetValue(MinimumProperty, value);
    }

    /// <summary>Largest value that can be typed.</summary>
    public decimal Maximum
    {
        get => GetValue(MaximumProperty);
        set => SetValue(MaximumProperty, value);
    }

    /// <summary>Left end of the slider; <see cref="Minimum"/> when not set.</summary>
    public decimal? SliderMinimum
    {
        get => GetValue(SliderMinimumProperty);
        set => SetValue(SliderMinimumProperty, value);
    }

    /// <summary>Right end of the slider; <see cref="Maximum"/> when not set.</summary>
    public decimal? SliderMaximum
    {
        get => GetValue(SliderMaximumProperty);
        set => SetValue(SliderMaximumProperty, value);
    }

    public decimal Step
    {
        get => GetValue(StepProperty);
        set => SetValue(StepProperty, value);
    }

    public decimal? DefaultValue
    {
        get => GetValue(DefaultValueProperty);
        set => SetValue(DefaultValueProperty, value);
    }

    private decimal Low => SliderMinimum ?? Minimum;

    private decimal High => SliderMaximum ?? Maximum;

    protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
    {
        base.OnApplyTemplate(e);
        Detach();

        _header = e.NameScope.Find<Control>(PartHeader);
        _slider = e.NameScope.Find<Slider>(PartSlider);
        _number = e.NameScope.Find<TextBox>(PartNumber);
        _reset = e.NameScope.Find<Button>(PartReset);

        if (_header is not null)
        {
            _header.DoubleTapped += OnReset;
        }

        if (_reset is not null)
        {
            _reset.Click += OnReset;
        }

        if (_slider is not null)
        {
            _slider.PropertyChanged += OnSliderPropertyChanged;
            // The slider handles these itself (thumb and track), so listen on the way down and to handled ones.
            _slider.AddHandler(PointerPressedEvent, OnSliderPressed, RoutingStrategies.Tunnel, handledEventsToo: true);
            _slider.AddHandler(PointerReleasedEvent, OnSliderReleased, RoutingStrategies.Bubble | RoutingStrategies.Tunnel, handledEventsToo: true);
            _slider.AddHandler(PointerCaptureLostEvent, OnCaptureLost, RoutingStrategies.Bubble | RoutingStrategies.Direct, handledEventsToo: true);
        }

        if (_number is not null)
        {
            _number.AddHandler(PointerPressedEvent, OnNumberPressed, RoutingStrategies.Tunnel);
            _number.AddHandler(PointerMovedEvent, OnNumberMoved, RoutingStrategies.Tunnel);
            _number.AddHandler(PointerReleasedEvent, OnNumberReleased, RoutingStrategies.Tunnel);
            _number.AddHandler(PointerCaptureLostEvent, OnNumberCaptureLost, RoutingStrategies.Direct | RoutingStrategies.Bubble);
            _number.AddHandler(KeyDownEvent, OnNumberKeyDown, RoutingStrategies.Tunnel);
            _number.LostFocus += OnNumberLostFocus;
        }

        Show();
    }

    private void Detach()
    {
        EndGesture();
        if (_header is not null)
        {
            _header.DoubleTapped -= OnReset;
        }

        if (_reset is not null)
        {
            _reset.Click -= OnReset;
        }

        if (_slider is not null)
        {
            _slider.PropertyChanged -= OnSliderPropertyChanged;
            _slider.RemoveHandler(PointerPressedEvent, OnSliderPressed);
            _slider.RemoveHandler(PointerReleasedEvent, OnSliderReleased);
            _slider.RemoveHandler(PointerCaptureLostEvent, OnCaptureLost);
        }

        if (_number is not null)
        {
            _number.RemoveHandler(PointerPressedEvent, OnNumberPressed);
            _number.RemoveHandler(PointerMovedEvent, OnNumberMoved);
            _number.RemoveHandler(PointerReleasedEvent, OnNumberReleased);
            _number.RemoveHandler(PointerCaptureLostEvent, OnNumberCaptureLost);
            _number.RemoveHandler(KeyDownEvent, OnNumberKeyDown);
            _number.LostFocus -= OnNumberLostFocus;
        }
    }

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == ValueProperty || change.Property == HeaderProperty || change.Property == DefaultValueProperty
            || change.Property == MinimumProperty || change.Property == MaximumProperty || change.Property == StepProperty
            || change.Property == SliderMinimumProperty || change.Property == SliderMaximumProperty)
        {
            Show();
        }
    }

    /// <summary>Puts the current value on the slider and in the number box; never writes <see cref="Value"/>.</summary>
    private void Show()
    {
        PseudoClasses.Set(":modified", DefaultValue is { } d && d != Value);
        _showing = true;
        try
        {
            if (_slider is not null)
            {
                _slider.Minimum = (double)Low;
                _slider.Maximum = (double)High;
                _slider.SmallChange = (double)Step;
                _slider.LargeChange = (double)Step * 10;
                _slider.Value = (double)Math.Clamp(Value, Low, Math.Max(Low, High));
                AutomationProperties.SetName(_slider, Header);
            }

            if (_number is not null)
            {
                _number.Text = Format(Value);
                AutomationProperties.SetName(_number, Header);
            }
        }
        finally
        {
            _showing = false;
        }
    }

    internal static string Format(decimal value) => value.ToString("0.##", CultureInfo.CurrentCulture);

    /// <summary>Reads a typed number; both the comma and the point are decimal separators.</summary>
    internal static decimal? Parse(string? text)
        => decimal.TryParse(text?.Trim().Replace(',', '.'), NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var value)
            ? value
            : null;

    private void SetByUser(decimal value) => SetCurrentValue(ValueProperty, Math.Round(Math.Clamp(value, Minimum, Maximum), 2));

    private decimal ToStep(decimal value) => Step > 0 ? Math.Round(value / Step, MidpointRounding.AwayFromZero) * Step : value;

    private void OnReset(object? sender, RoutedEventArgs e)
    {
        if (DefaultValue is { } value)
        {
            SetByUser(value);
            e.Handled = true;
        }
    }

    // ---------------------------------------------------------------- gesture

    private void BeginGesture()
    {
        if (!_inGesture)
        {
            _inGesture = true;
            RaiseEvent(new RoutedEventArgs(GestureStartedEvent, this));
        }
    }

    private void EndGesture()
    {
        if (_inGesture)
        {
            _inGesture = false;
            RaiseEvent(new RoutedEventArgs(GestureCompletedEvent, this));
        }
    }

    // ---------------------------------------------------------------- slider

    private void OnSliderPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == RangeBase.ValueProperty && !_showing && _slider is not null)
        {
            SetByUser(ToStep((decimal)_slider.Value));
        }
    }

    private void OnSliderPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.GetCurrentPoint(_slider).Properties.IsLeftButtonPressed)
        {
            BeginGesture();
        }
    }

    private void OnSliderReleased(object? sender, PointerReleasedEventArgs e) => EndGesture();

    private void OnCaptureLost(object? sender, PointerCaptureLostEventArgs e) => EndGesture();

    // ---------------------------------------------------------------- number

    private void OnNumberPressed(object? sender, PointerPressedEventArgs e)
    {
        // While typing, the box is a normal text box (caret, selection).
        if (_number is null || _number.IsFocused || !e.GetCurrentPoint(_number).Properties.IsLeftButtonPressed)
        {
            return;
        }

        _pressed = e.GetPosition(this);
        _pressedValue = Value;
        e.Pointer.Capture(_number);
        e.Handled = true;
    }

    private void OnNumberMoved(object? sender, PointerEventArgs e)
    {
        if (_pressed is not { } start)
        {
            return;
        }

        e.Handled = true;
        var dx = e.GetPosition(this).X - start.X;
        if (!_inGesture && Math.Abs(dx) < DragThreshold)
        {
            return;
        }

        BeginGesture();
        PseudoClasses.Set(":scrubbing", true);
        var fine = e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? 0.2 : 1;
        SetByUser(ToStep(_pressedValue + (decimal)(dx * fine * (double)(High - Low) / PixelsPerRange)));
    }

    private void OnNumberReleased(object? sender, PointerReleasedEventArgs e)
    {
        if (_pressed is null || _number is null)
        {
            return;
        }

        var clicked = !_inGesture;
        EndScrub();
        e.Pointer.Capture(null);
        e.Handled = true;
        if (clicked)
        {
            _number.Focus(NavigationMethod.Pointer);
            _number.SelectAll();
        }
    }

    private void OnNumberCaptureLost(object? sender, PointerCaptureLostEventArgs e) => EndScrub();

    private void EndScrub()
    {
        _pressed = null;
        PseudoClasses.Set(":scrubbing", false);
        EndGesture();
    }

    private void OnNumberKeyDown(object? sender, KeyEventArgs e)
    {
        var big = e.KeyModifiers.HasFlag(KeyModifiers.Shift) ? 10 : 1;
        switch (e.Key)
        {
            case Key.Up:
                CommitText();
                SetByUser(Value + (Step * big));
                break;
            case Key.Down:
                CommitText();
                SetByUser(Value - (Step * big));
                break;
            case Key.Enter:
                CommitText();
                _number?.SelectAll();
                break;
            case Key.Escape:
                Show();
                _number?.SelectAll();
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    private void OnNumberLostFocus(object? sender, RoutedEventArgs e) => CommitText();

    /// <summary>Takes the typed number; anything else puts the current value back.</summary>
    private void CommitText()
    {
        if (_number?.Text is { } text && text != Format(Value) && Parse(text) is { } value)
        {
            SetByUser(value);
        }

        Show();
    }
}
