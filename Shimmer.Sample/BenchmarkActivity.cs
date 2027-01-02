using System.Diagnostics;
using Android.Animation;
using Android.Content;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.OS;
using Android.Views;
using Android.Widget;
using AndroidX.AppCompat.App;
using Shimmer.NET.Drawables;
using Shimmer.NET.Widgets;
using AlertDialog = AndroidX.AppCompat.App.AlertDialog;

namespace Shimmer.Sample;

/// <summary>Manual, repeatable Android window-rendering benchmark, separate from library hot paths.</summary>
[Activity(Label = "Performance laboratory", Theme = "@style/Theme.AppCompat.Light.NoActionBar", Exported = false)]
public sealed class BenchmarkActivity : AppCompatActivity
{
    private const int WarmupMs = 1_500;
    private const int SampleMs = 4_500;
    private readonly List<ShimmerFrameLayout> _cells = new(100);
    private readonly List<GradientDrawable> _shapes = new(100);
    private readonly List<LinearLayout> _rows = new(10);
    private FrameLayout _viewport = null!;
    private TextView _status = null!;
    private Spinner _count = null!, _mode = null!;
    private CheckBox _repeatDelay = null!;
    private Button _run = null!, _suite = null!, _stop = null!, _copy = null!, _details = null!;
    private LinearLayout? _grid;
    private CancellationTokenSource? _runCancellation;
    private string _report = "";
    private bool _foreground;
    private static readonly int[] Counts = [1, 20, 100];
    #if DEBUG
    private const string BuildConfiguration = "Debug";
#else
    private const string BuildConfiguration = "Release";
#endif
    private static readonly string[] Modes = ["Overlay / independent", "Overlay / shared", "Mask / independent", "Mask / shared"];
    private static readonly Color Ink = Color.Rgb(25, 43, 48);
    private int Dp(float dp) => (int)Math.Round(dp * Resources!.DisplayMetrics!.Density);

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        Window?.AddFlags(WindowManagerFlags.KeepScreenOn);
        var root = new LinearLayout(this) { Orientation = Orientation.Vertical };
        root.SetPadding(Dp(16), Dp(12), Dp(16), Dp(12));
        root.SetBackgroundColor(Color.Rgb(248, 249, 247));
        root.AddView(new TextView(this) { Text = "RENDERING LAB", TextSize = 12 });
        var title = new TextView(this) { Text = "Measure shimmer", TextSize = 26 };
        title.SetTextColor(Ink);
        root.AddView(title);
        root.AddView(new TextView(this) { Text = "Real window timing • fixed viewport • no network", TextSize = 12 });
        root.AddView(new TextView(this) { Text = "Placeholders", TextSize = 12 });
        _count = MakeSpinner(["1 view", "20 views", "100 views"]);
        _count.SetSelection(1);
        root.AddView(_count, new LinearLayout.LayoutParams(-1, Dp(42)));
        root.AddView(new TextView(this) { Text = "Rendering mode", TextSize = 12 });
        _mode = MakeSpinner(Modes);
        _mode.SetSelection(1);
        root.AddView(_mode, new LinearLayout.LayoutParams(-1, Dp(42)));
        _repeatDelay = new CheckBox(this) { Text = "1 s repeat delay (optional)", TextSize = 12 };
        root.AddView(_repeatDelay, new LinearLayout.LayoutParams(-1, Dp(40)));
        _run = new Button(this) { Text = "Run selected" };
        _suite = new Button(this) { Text = "Run all 12" };
        _stop = new Button(this) { Text = "Stop", Enabled = false };
        _copy = new Button(this) { Text = "Copy", Enabled = false };
        _details = new Button(this) { Text = "Results", Enabled = false };
        root.AddView(ButtonRow(_run, _suite, _stop));
        root.AddView(ButtonRow(_details, _copy));
        _status = new TextView(this)
        {
            Text = "Ready. 1.5 s warmup + 4.5 s measurement per case. Keep this screen in focus.",
            TextSize = 12
        };
        root.AddView(_status, new LinearLayout.LayoutParams(-1, Dp(64)));
        _viewport = new FrameLayout(this);
        _viewport.SetBackgroundColor(Color.Rgb(236, 240, 238));
        root.AddView(_viewport, new LinearLayout.LayoutParams(-1, 0, 1f));
        var safeArea = new FrameLayout(this);
        safeArea.SetFitsSystemWindows(true);
        safeArea.AddView(root, new FrameLayout.LayoutParams(-1, -1));
        SetContentView(safeArea);
        _run.Click += (_, _) => StartRun(false);
        _suite.Click += (_, _) => StartRun(true);
        _stop.Click += (_, _) => _runCancellation?.Cancel();
        _details.Click += (_, _) => ShowReport();
        _copy.Click += (_, _) =>
        {
            if (GetSystemService(ClipboardService) is Android.Content.ClipboardManager clipboard)
            {
                using var clip = ClipData.NewPlainText("Shimmer rendering lab", _report);
                clipboard.PrimaryClip = clip;
            }
        };
    }

    private Spinner MakeSpinner(string[] items)
    {
        var spinner = new Spinner(this);
        var adapter = new ArrayAdapter<string>(this, Android.Resource.Layout.SimpleSpinnerItem, items);
        adapter.SetDropDownViewResource(Android.Resource.Layout.SimpleSpinnerDropDownItem);
        spinner.Adapter = adapter;
        return spinner;
    }

    private LinearLayout ButtonRow(params Button[] buttons)
    {
        var row = new LinearLayout(this) { Orientation = Orientation.Horizontal };
        foreach (var button in buttons)
        {
            button.SetAllCaps(false);
            row.AddView(button, new LinearLayout.LayoutParams(0, Dp(48), 1f));
        }
        return row;
    }

    protected override void OnResume()
    {
        base.OnResume();
        _foreground = true;
    }

    protected override void OnPause()
    {
        _foreground = false;
        _runCancellation?.Cancel();
        base.OnPause();
    }

    public override void OnWindowFocusChanged(bool hasFocus)
    {
        base.OnWindowFocusChanged(hasFocus);
        if (!hasFocus) _runCancellation?.Cancel();
    }

    private async void StartRun(bool suite)
    {
        if (_runCancellation != null || !_foreground || !HasWindowFocus) return;
        if (OperatingSystem.IsAndroidVersionAtLeast(26) && !ValueAnimator.AreAnimatorsEnabled())
        {
            _status.Text = "System animations disabled. Enable animations in Android accessibility/developer settings first.";
            return;
        }
        if (_viewport.IsHardwareAccelerated != true)
        {
            _status.Text = "Hardware acceleration unavailable; Window FrameMetrics needs the hardware renderer.";
            return;
        }
        if (_viewport.Width < Dp(80) || _viewport.Height < Dp(80))
        {
            _status.Text = "Insufficient visible area. Use portrait or a larger screen.";
            return;
        }

        var cts = new CancellationTokenSource();
        _runCancellation = cts;
        _report = "";
        SetRunning(true);
        var results = new List<string>();
        int repeatDelay = _repeatDelay.Checked ? 1000 : 0;
        // All allocations for listeners and the result buffer occur outside the sample window.
        string header = $"Shimmer rendering lab | {Build.Manufacturer} {Build.Model} | API {(int)Build.VERSION.SdkInt}\n"
            + $"{BuildConfiguration} | {System.Runtime.InteropServices.RuntimeInformation.FrameworkDescription} | {System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture}\nViewport {_viewport.Width} × {_viewport.Height} px | {RefreshRate():F1} Hz (startup) | {SampleMs / 1000.0:F1}s per case | 1200 ms sweep + {repeatDelay} ms delay\n"
            + "Total frame duration (ms); API 31+ OS deadline where available, otherwise estimated display interval.\n"
            + "UI managed-thread allocations + process CPU; includes app, bindings and measurement overhead. Not native/GPU allocation, battery or display FPS.\n";
        try
        {
            if (suite)
            {
                foreach (int count in Counts)
                    for (int mode = 0; mode < Modes.Length; mode++)
                        results.Add(await MeasureAsync(count, mode, repeatDelay, cts.Token));
            }
            else
            {
                results.Add(await MeasureAsync(Counts[_count.SelectedItemPosition], _mode.SelectedItemPosition, repeatDelay, cts.Token));
            }
            _status.Text = $"Done: {results.Count} measured case(s). Open Results or Copy.";
        }
        catch (System.OperationCanceledException)
        {
            if (_foreground) _status.Text = "Stopped or focus lost. Partial completed cases retained.";
        }
        catch (Exception ex)
        {
            Android.Util.Log.Error("ShimmerBench", ex.ToString());
            if (_foreground) _status.Text = "Benchmark unavailable: " + ex.Message;
        }
        finally
        {
            ClearGrid();
            _report = header + string.Join("\n\n", results);
            _runCancellation = null;
            cts.Dispose();
            if (!IsDestroyed) SetRunning(false);
        }
    }

    private float RefreshRate()
    {
        float rate = _viewport.Display?.RefreshRate ?? 60f;
        return float.IsFinite(rate) && rate > 0f ? rate : 60f;
    }

    private async Task<string> MeasureAsync(int count, int mode, int repeatDelay, CancellationToken token)
    {
        token.ThrowIfCancellationRequested();
        _status.Text = $"{count} views | {Modes[mode]}\nWarming up…";
        BuildGrid(count, mode, repeatDelay);
        await Task.Delay(WarmupMs, token);
        token.ThrowIfCancellationRequested();
        int sharing = 0;
        foreach (var cell in _cells)
            if (cell.ShimmerDrawable.IsUsingSharedShader) sharing++;
        float rate = RefreshRate();
        long intervalNs = (long)(1e9 / rate);
        // No progress UI updates or scrolling during the measurement interval.
        _status.Text = $"{count} views | {Modes[mode]} ({sharing} sharing)\nMeasuring; keep the screen still…";
        await Task.Delay(100, token); // exclude status label redraw

        var window = Window ?? throw new InvalidOperationException("No active Android window.");
        using var recorder = new FrameRecorder(intervalNs);
        using var thread = new HandlerThread("ShimmerFrameMetrics");
        thread.Start();
        using var handler = new Handler(thread.Looper!);
        bool registered = false;
        try
        {
            window.AddOnFrameMetricsAvailableListener(recorder, handler);
            registered = true;
            long startWall = Stopwatch.GetTimestamp();
            long startCpu = Android.OS.Process.ElapsedCpuTime;
            long startAllocated = GC.GetAllocatedBytesForCurrentThread();
            int uiThread = System.Environment.CurrentManagedThreadId;
            recorder.Begin();
            await Task.Delay(SampleMs, token);
            long allocated = GC.GetAllocatedBytesForCurrentThread() - startAllocated;
            long cpuMs = Android.OS.Process.ElapsedCpuTime - startCpu;
            double wallMs = Stopwatch.GetElapsedTime(startWall).TotalMilliseconds;
            var data = recorder.End();
            token.ThrowIfCancellationRequested();
            if (System.Environment.CurrentManagedThreadId != uiThread)
                throw new InvalidOperationException("Measurement did not return to the UI thread.");

            double cpuPct = cpuMs / wallMs * 100;
            var s = data.Statistics;
            string frames = s.Count == 0 ? "No steady-state frame timing reports; animation or rendering may be disabled."
                : FormattableString.Invariant($"Frames reported {s.Count} | mean {s.MeanMs:F2} | p50 {s.MedianMs:F2} | p95 {s.P95Ms:F2} | max {s.MaxMs:F2} ms");
            string miss = data.DeadlineCount > 0 ? $"OS deadline misses {data.DeadlineMisses}/{data.DeadlineCount}" : "OS deadline unavailable";
            string estimate = data.EstimatedCount > 0 ? $" | estimated interval exceedances {data.EstimatedMisses}/{data.EstimatedCount} at {rate:F1} Hz" : "";
            // No inference of actual dropped display frames from the callback loss counter.
            return $"{count} views • {Modes[mode]} • {sharing} sharing\n{frames}\n{miss}{estimate}\n"
                + FormattableString.Invariant($"CPU {cpuPct:F1}% (one core = 100%) | UI managed {allocated:N0} B over {wallMs / 1000:F2}s ({allocated / (wallMs / 1000):N0} B/s)\n")
                + $"Lost metric reports {data.LostReports}; first-draw/invalid excluded {data.Excluded}; capacity overflow {data.Overflow}";
        }
        finally
        {
            recorder.Stop();
            if (registered) window.RemoveOnFrameMetricsAvailableListener(recorder);
            thread.QuitSafely();
            // Drain callbacks before disposing Java listener peers, without blocking the UI.
            await Task.Run(() => thread.Join());
        }
    }

    private void BuildGrid(int count, int mode, int repeatDelay)
    {
        ClearGrid();
        bool shared = mode % 2 == 1;
        bool mask = mode >= 2;
        int columns = count == 1 ? 1 : count == 20 ? 4 : 10;
        int rows = count / columns;
        int gutter = Dp(2);
        int width = (_viewport.Width - gutter * columns * 2) / columns;
        int height = (_viewport.Height - gutter * rows * 2) / rows;
        if (width <= 0 || height <= 0) throw new InvalidOperationException("Viewport too small for stress-grid cells.");

        _grid = shared
            ? new ShimmerGroup(this) { Duration = 1200, RepeatDelay = repeatDelay, UseSharedShader = true }
            : new LinearLayout(this);
        _grid.Orientation = Orientation.Vertical;
        _grid.SetGravity(GravityFlags.Center);
        for (int r = 0; r < rows; r++)
        {
            var row = new LinearLayout(this) { Orientation = Orientation.Horizontal };
            _rows.Add(row);
            for (int c = 0; c < columns; c++)
            {
                var frame = new ShimmerFrameLayout(this);
                _cells.Add(frame);
                var shape = new GradientDrawable();
                shape.SetColor(Color.Rgb(197, 211, 207));
                shape.SetCornerRadius(Dp(5));
                _shapes.Add(shape);
                frame.Background = shape;
                // Transparent base in overlay mode keeps the placeholder visible; mask mode
                // deliberately goes through SrcIn compositing and paints its own base.
                var drawable = frame.ShimmerDrawable;
                drawable.UseMask = mask;
                drawable.MaskUsesBaseColor = mask;
                drawable.BaseColor = mask ? Color.Rgb(197, 211, 207) : Color.Transparent;
                drawable.HighlightColor = Color.White;
                drawable.Duration = 1200;
                drawable.RepeatDelay = repeatDelay;
                drawable.Style = ShimmerStyle.Sweep;
                var lp = new LinearLayout.LayoutParams(width, height);
                lp.SetMargins(gutter, gutter, gutter, gutter);
                row.AddView(frame, lp);
                frame.SetState(ShimmerState.Loading, false);
            }
            _grid.AddView(row);
        }
        _viewport.AddView(_grid, new FrameLayout.LayoutParams(-1, -1));
    }

    private void ClearGrid()
    {
        if (_grid == null) return;
        // Stop clock before removing nested children, so they don't restart during detach.
        foreach (var frame in _cells) frame.SetState(ShimmerState.Content, false);
        if (_grid is ShimmerGroup group) group.Stop();
        _viewport.RemoveView(_grid);
        foreach (var row in _rows) row.RemoveAllViews();
        _grid.RemoveAllViews();
        foreach (var frame in _cells)
        {
            frame.Background = null;
            frame.Dispose();
        }
        foreach (var row in _rows) row.Dispose();
        foreach (var shape in _shapes) shape.Dispose();
        _cells.Clear();
        _rows.Clear();
        _shapes.Clear();
        _grid.Dispose();
        _grid = null;
    }

    private void SetRunning(bool running)
    {
        _repeatDelay.Enabled = _count.Enabled = _mode.Enabled = _run.Enabled = _suite.Enabled = !running;
        _stop.Enabled = running;
        _details.Enabled = _copy.Enabled = !running && _report.Length > 0;
    }

    private void ShowReport()
    {
        if (_report.Length == 0) return;
        var output = new TextView(this) { Text = _report, TextSize = 13 };
        output.SetTextIsSelectable(true);
        output.SetPadding(Dp(16), Dp(8), Dp(16), Dp(8));
        var scroll = new ScrollView(this);
        scroll.AddView(output);
        using var builder = new AlertDialog.Builder(this);
        builder.SetTitle("Benchmark results");
        builder.SetView(scroll);
        builder.SetPositiveButton("Close", (_, _) => { });
        builder.Show();
    }
}

/// <summary>Bounded primitive-only listener. Android reuses FrameMetrics, so never retain it.</summary>
internal sealed class FrameRecorder(long displayIntervalNs) : Java.Lang.Object, Window.IOnFrameMetricsAvailableListener
{
    private readonly long[] _times = new long[8192];
    private readonly object _gate = new();
    private bool _running;
    private int _count, _deadlineCount, _deadlineMisses, _estimatedCount, _estimatedMisses, _excluded, _overflow;
    private long _lost;

    internal void Begin() { lock (_gate) _running = true; }
    internal void Stop() { lock (_gate) _running = false; }

    public void OnFrameMetricsAvailable(Window? window, FrameMetrics? frameMetrics, int dropCountSinceLastInvocation)
    {
        lock (_gate)
        {
            if (!_running || frameMetrics is null) return;
            _lost += Math.Max(dropCountSinceLastInvocation, 0);
            if (frameMetrics.GetMetric((int)FrameMetricsId.FirstDrawFrame) == 1)
            {
                _excluded++;
                return;
            }
            long total = frameMetrics.GetMetric((int)FrameMetricsId.TotalDuration);
            if (total < 0)
            {
                _excluded++;
                return;
            }
            if (_count == _times.Length)
            {
                _overflow++;
                return;
            }
            _times[_count++] = total;
            long deadline = OperatingSystem.IsAndroidVersionAtLeast(31) ? frameMetrics.GetMetric((int)FrameMetricsId.Deadline) : -1;
            if (deadline > 0)
            {
                _deadlineCount++;
                if (BenchmarkStatistics.MissesDeadline(total, deadline)) _deadlineMisses++;
            }
            else if (displayIntervalNs > 0)
            {
                _estimatedCount++;
                if (BenchmarkStatistics.MissesDeadline(total, displayIntervalNs)) _estimatedMisses++;
            }
        }
    }

    internal Report End()
    {
        lock (_gate)
        {
            _running = false;
            return new(BenchmarkStatistics.Calculate(_times.AsSpan(0, _count)), _deadlineCount, _deadlineMisses,
                _estimatedCount, _estimatedMisses, _lost, _excluded, _overflow);
        }
    }

    internal readonly record struct Report(BenchmarkStatistics Statistics, int DeadlineCount, int DeadlineMisses,
        int EstimatedCount, int EstimatedMisses, long LostReports, int Excluded, int Overflow);
}
