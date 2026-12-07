using Microsoft.Maui.Accessibility;
using Microsoft.Maui.Controls;
using Microsoft.Maui.Devices;
using ItsTimeToPray.App.Resources.Languages;
using ItsTimeToPray.App.Services;

namespace ItsTimeToPray.App.Controls;

/// <summary>
/// Electronic tasbih: one counter, one goal, a running round total.
/// Every tap is written to <see cref="Settings"/> straight away, so
/// closing the tab or the app never loses beads the user already made.
/// </summary>
public partial class TasbihView : ContentView
{
    /// <summary>Goals the picker offers; 0 means "count with no target".</summary>
    private static readonly int[] TargetChoices = [0, 33, 99, 100, 300, 1000];

    public TasbihView()
    {
        InitializeComponent();
        BuildTargetChoices();
        Render();
    }

    /// <summary>
    /// Fill the goal picker: the first row is a translated sentence, the
    /// rest are plain numbers, and the stored goal is re-selected so the
    /// control shows what the counter is actually working toward.
    /// </summary>
    private void BuildTargetChoices()
    {
        // Read the stored goal first: adding items can move SelectedIndex,
        // and OnTargetChanged writes straight back to Settings — reading
        // afterwards could pick up a value this method just overwrote.
        var saved = Array.IndexOf(TargetChoices, Settings.TasbihTarget);

        TargetPicker.Items.Clear();

        for (var i = 0; i < TargetChoices.Length; i++)
            TargetPicker.Items.Add(i == 0
                ? Localizer.Get("TasbihNoTarget")
                : TargetChoices[i].ToString());

        TargetPicker.SelectedIndex = saved >= 0 ? saved : 0;
    }

    /// <summary>Repaint the count, the goal and the round total from storage.</summary>
    private void Render()
    {
        var count = Settings.TasbihCount;
        var target = Settings.TasbihTarget;
        var rounds = Settings.TasbihRounds;

        CountLabel.Text = count.ToString();

        // The number is also the label's spoken description: the button name
        // alone ("Count") would leave a screen-reader user with no idea how
        // many beads are already on the string.
        SemanticProperties.SetDescription(CountLabel, count.ToString());

        TargetLabel.Text = target > 0
            ? Localizer.Format("TasbihTargetLine", target)
            : Localizer.Get("TasbihNoTarget");

        RoundsLabel.Text = Localizer.Format("TasbihRounds", rounds);
        RoundsLabel.IsVisible = target > 0 || rounds > 0;
    }

    private void OnIncrementClicked(object? sender, EventArgs e)
    {
        var target = Settings.TasbihTarget;
        var count = Settings.TasbihCount + 1;

        if (target > 0 && count >= target)
        {
            // The goal is met: close the round and open the next one in the
            // same press — no separate "finish" step to remember halfway
            // through a dhikr. The spoken line confirms what just happened.
            Settings.TasbihCount = 0;
            Settings.TasbihRounds++;
            Render();
            Pulse();
            SemanticScreenReader.Announce(Localizer.Format("TasbihTargetReached", target));
            return;
        }

        Settings.TasbihCount = count;
        Render();
        Pulse();
        SemanticScreenReader.Announce(count.ToString());
    }

    private void OnTargetChanged(object? sender, EventArgs e)
    {
        var index = TargetPicker.SelectedIndex;
        Settings.TasbihTarget = index >= 0 && index < TargetChoices.Length
            ? TargetChoices[index]
            : 0;

        Render();
    }

    private async void OnResetClicked(object? sender, EventArgs e)
    {
        // Resetting is destructive and one press away from the counting
        // button, so it always asks first — a mis-tap must not wipe a
        // round already completed.
        var confirmed = await Shell.Current.DisplayAlertAsync(
            Localizer.Get("TasbihReset"),
            Localizer.Get("TasbihConfirmReset"),
            Localizer.Get("TasbihYes"),
            Localizer.Get("TasbihNo"));

        if (!confirmed)
            return;

        Settings.TasbihCount = 0;
        Settings.TasbihRounds = 0;
        Render();
        SemanticScreenReader.Announce("0");
    }

    /// <summary>
    /// A short physical tick so the bead is felt as well as heard, honouring
    /// the vibration switch in Settings. Haptics first (a tap is lighter and
    /// works on iOS too), plain vibration as the fallback.
    /// </summary>
    private static void Pulse()
    {
        if (!Settings.VibrationEnabled)
            return;

        if (HapticFeedback.IsSupported)
        {
            HapticFeedback.Perform(HapticFeedbackType.Click);
            return;
        }

        if (Vibration.IsSupported)
            Vibration.Vibrate(TimeSpan.FromMilliseconds(40));
    }
}
