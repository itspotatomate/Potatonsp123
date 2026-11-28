using Android.App;
using Android.Widget;
using LibHac.Common;

namespace NxExtractorApp;

/// <summary>Android version of MainForm.UiProgress: feeds LibHac/Extractor progress into a ProgressBar (0..1000).</summary>
public sealed class AndroidProgress : IProgressReport
{
    public const int Max = 1000;

    private readonly Activity _owner;
    private readonly Android.Widget.ProgressBar _bar;
    private long _total, _value;
    private int _shown = -1;

    public AndroidProgress(Activity owner, Android.Widget.ProgressBar bar) { _owner = owner; _bar = bar; }

    public void Report(long value) { _value = value; Update(); }
    public void ReportAdd(long value) { _value += value; Update(); }
    public void SetTotal(long value) { _total = value; _value = 0; Update(); }
    public void LogMessage(string message) { }

    private void Update()
    {
        if (_total <= 0) return;
        int v = (int)Math.Clamp(_value * Max / _total, 0, Max);
        // Only touch the UI when the bar actually moves: thousands of tiny files would otherwise flood it.
        if (v == _shown) return;
        _shown = v;
        _owner.RunOnUiThread(() => _bar.Progress = v);
    }
}
