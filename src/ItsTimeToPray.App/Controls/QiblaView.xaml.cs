using Microsoft.Maui.Accessibility;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Devices.Sensors;
using ItsTimeToPray.App.Resources.Languages;
using ItsTimeToPray.App.Services;
using ItsTimeToPray.Core.Calculations;

namespace ItsTimeToPray.App.Controls;

/// <summary>
/// Qibla direction: a bearing from wherever the app thinks the user is,
/// the distance to the Kaaba, and — on a device that has a compass — a
/// dial that turns with the phone plus a spoken "you are facing it" or
/// "turn N° to your right".
///
/// The bearing and the distance are pure geometry, so they are correct on
/// every platform. The compass is optional: Windows desktops have none, so
/// there the dial simply sits north-up and no turn instruction is offered,
/// because telling someone to turn right while their heading is unknown
/// would be a lie.
/// </summary>
public partial class QiblaView : ContentView
{
    /// <summary>Within this many degrees of the Qibla counts as "facing it".</summary>
    private const double FacingToleranceDegrees = 8;

    /// <summary>
    /// Spoken turn instructions are rounded to whole 10° steps. A resting
    /// magnetometer drifts by a degree or two, and without the step the
    /// user would hear the same instruction re-announced for every degree.
    /// </summary>
    private const int SpeechStepDegrees = 10;

    private readonly PrayerScheduleService _schedule = new();

    private double _bearing;
    private double _distanceKm;
    private double _heading;
    private bool _subscribed;

    /// <summary>Last instruction spoken, so a steady compass stays quiet.</summary>
    private string _lastSpoken = string.Empty;

    public QiblaView() => InitializeComponent();

    /// <summary>Called when the Qibla tab opens or the page comes back.</summary>
    public void Resume()
    {
        Render();
        StartCompass();
    }

    /// <summary>
    /// Called when the tab is left. Stops the sensor and detaches the
    /// handler so an unused tab never drains the battery, and so the
    /// discarded view cannot keep itself alive through a static event.
    /// </summary>
    public void Pause()
    {
        if (Compass.IsMonitoring)
            Compass.Stop();

        if (_subscribed)
        {
            Compass.ReadingChanged -= OnCompassReading;
            _subscribed = false;
        }

        _lastSpoken = string.Empty;
    }

    /// <summary>Work out the direction from the location the app resolved.</summary>
    private void Render()
    {
        var location = _schedule.ResolveLocation();

        _bearing = QiblaCalculator.BearingDegrees(location.Coordinates);
        _distanceKm = QiblaCalculator.DistanceKm(location.Coordinates);

        var lang = Localizer.IsArabic ? "ar" : "en";
        var place = _schedule.GetPlaceName(location, lang);

        PlaceLabel.Text = string.IsNullOrEmpty(place)
            ? Localizer.Get("QiblaTitle")
            : Localizer.Format("QiblaFrom", place);

        DegreesLabel.Text = Localizer.Format("QiblaDegrees", (int)Math.Round(_bearing));
        DistanceLabel.Text = Localizer.Format("QiblaDistance", (int)Math.Round(_distanceKm));

        if (Compass.IsSupported)
        {
            // The dial turns with the device, so the spoken instruction is
            // meaningful: this device really does know which way is north.
            StatusLabel.IsVisible = true;
            HintLabel.Text = Localizer.Get("QiblaCompassHint");
            SpeakInstruction();
        }
        else
        {
            // No sensor: show the direction relative to north and say why
            // no turn instruction appears, rather than leaving a blank.
            _heading = 0;
            StatusLabel.IsVisible = false;
            StatusLabel.Text = string.Empty;
            HintLabel.Text = Localizer.Get("QiblaCompassOff");
            _lastSpoken = string.Empty;
        }

        HintLabel.IsVisible = true;

        // Paint the dial for the first time (heading is 0 until a reading
        // arrives, which is the correct plain north-up picture).
        ApplyRotation();

        // Keep the stored message in step with what is on screen, so the
        // first compass reading only speaks when the instruction differs.
        if (StatusLabel.IsVisible)
            _lastSpoken = StatusLabel.Text;
    }

    private void StartCompass()
    {
        if (!Compass.IsSupported)
            return;

        if (!_subscribed)
        {
            Compass.ReadingChanged += OnCompassReading;
            _subscribed = true;
        }

        if (!Compass.IsMonitoring)
            Compass.Start(SensorSpeed.UI);
    }

    private void OnCompassReading(object? sender, CompassChangedEventArgs e)
    {
        _heading = e.Reading.HeadingMagneticNorth;

        // Sensor callbacks arrive off the UI thread; the dial and the
        // live-region announcement both need the main one.
        MainThread.BeginInvokeOnMainThread(() =>
        {
            ApplyRotation();
            SpeakInstruction();
        });
    }

    /// <summary>
    /// Point the dial. The rose turns by −heading so "شمال" sits where
    /// north actually is relative to the screen, and the arrow's own
    /// rotation adds the bearing — the two compose to bearing − heading,
    /// which is exactly the direction the user must face. With no compass
    /// the heading stays 0, giving the plain north-up picture.
    /// </summary>
    private void ApplyRotation()
    {
        RoseGrid.Rotation = -_heading;
        ArrowLabel.Rotation = _bearing;
    }

    /// <summary>Show the current instruction and speak it only when it changed.</summary>
    private void SpeakInstruction()
    {
        if (!Compass.IsSupported || !StatusLabel.IsVisible)
            return;

        var turn = QiblaCalculator.RelativeTurnDegrees(_heading, _bearing);
        var message = DescribeTurn(turn);

        StatusLabel.Text = message;

        if (message == _lastSpoken)
            return;

        _lastSpoken = message;
        SemanticScreenReader.Announce(message);
    }

    /// <summary>The instruction for a turn, rounded to whole 10° steps.</summary>
    private string DescribeTurn(double turn)
    {
        if (Math.Abs(turn) <= FacingToleranceDegrees)
            return Localizer.Get("QiblaFacing");

        var steps = (int)Math.Round(Math.Abs(turn) / SpeechStepDegrees);
        var degrees = Math.Max(1, steps) * SpeechStepDegrees;

        return turn > 0
            ? Localizer.Format("QiblaTurnRight", degrees)
            : Localizer.Format("QiblaTurnLeft", degrees);
    }
}
