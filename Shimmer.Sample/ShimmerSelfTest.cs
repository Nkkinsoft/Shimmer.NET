using Android.App;
using Android.Graphics;
using Android.Graphics.Drawables;
using Android.Util;
using Android.Views;
using Android.Widget;
using AndroidX.RecyclerView.Widget;
using Shimmer.NET.Drawables;
using Shimmer.NET.Helpers;
using Shimmer.NET.Widgets;
using Orientation = Android.Widget.Orientation;

namespace Shimmer.Sample;

/// <summary>
/// On-device verification of every library feature. Runs against real views attached to the
/// activity window; results go to logcat (tag "ShimmerTest") and back to the caller.
/// </summary>
public class ShimmerSelfTest
{
    private const string Tag = "ShimmerTest";

    private readonly Activity _activity;
    private readonly List<string> _lines = new();
    private LinearLayout _host = null!;
    private int _pass;
    private int _fail;

    public ShimmerSelfTest(Activity activity) => _activity = activity;

    public int Passed => _pass;
    public int Failed => _fail;
    public IReadOnlyList<string> Lines => _lines;

    private int Dp(float v) => (int)Math.Round(v * _activity.Resources!.DisplayMetrics!.Density);

    private void Check(bool ok, string name, string detail = "")
    {
        string line = ok ? $"PASS {name}" : $"FAIL {name} {detail}";
        if (ok) _pass++; else _fail++;
        _lines.Add(line);
        Log.Info(Tag, line);
    }

    private void Eq<T>(T actual, T expected, string name) where T : notnull
        => Check(EqualityComparer<T>.Default.Equals(actual, expected), name, $"(expected {expected}, got {actual})");

    private void Near(float actual, float expected, string name)
        => Check(Math.Abs(actual - expected) < 0.001f, name, $"(expected {expected}, got {actual})");

    private async Task Section(string name, Func<Task> body)
    {
        Log.Info(Tag, $"--- {name}");
        try
        {
            _host.RemoveAllViews();
            await body();
        }
        catch (Exception ex)
        {
            Check(false, $"{name} threw", ex.ToString());
        }
    }

    public async Task RunAsync()
    {
        var content = _activity.FindViewById<ViewGroup>(Android.Resource.Id.Content)!;
        _host = new LinearLayout(_activity) { Orientation = Orientation.Vertical };
        _host.SetBackgroundColor(Color.White);
        _host.Elevation = 100f;
        content.AddView(_host, new FrameLayout.LayoutParams(-1, -1));

        try
        {
            await Section("XML inflation and attributes", XmlInflation);
            await Section("State machine", StateMachine);
            await Section("Pause/Resume/visibility/focus", Lifecycle);
            await Section("ShimmerGroup clock", GroupClock);
            await Section("ShimmerGroup shared shader", SharedShader);
            await Section("ShimmerGroup stagger", Stagger);
            await Section("XML attributes, RTL, scroll", AttrsRtlScroll);
            await Section("AutoSkeleton", AutoSkeleton);
            await Section("ShimmerRecyclerView", RecyclerViewTests);
            await Section("Presets", Presets);
            await Section("Drawable input normalization", Normalization);
            await Section("Drawing smoke", DrawingSmoke);
        }
        finally
        {
            content.RemoveView(_host);
        }

        string summary = $"SUMMARY pass={_pass} fail={_fail}";
        _lines.Add(summary);
        Log.Info(Tag, summary);
    }

    private async Task XmlInflation()
    {
        var root = _activity.LayoutInflater.Inflate(Resource.Layout.test_widgets, _host, false)!;
        _host.AddView(root);
        await Task.Delay(600);

        var frame = root.FindViewById<ShimmerFrameLayout>(Resource.Id.testFrame)!;
        var d = frame.ShimmerDrawable;
        Eq(d.BaseColor.ToArgb(), new Color(0x11, 0x22, 0x33, 200).ToArgb(), "frame base color+alpha");
        Eq(d.HighlightColor.ToArgb(), new Color(0x44, 0x55, 0x66, 180).ToArgb(), "frame highlight color+alpha");
        Near(d.Angle, 30f, "frame angle");
        Eq(d.Duration, 1234L, "frame duration");
        Eq(d.RepeatCount, 3, "frame repeat count");
        Eq(d.RepeatMode, Android.Animation.ValueAnimatorRepeatMode.Reverse, "frame repeat mode");
        Eq(d.RepeatDelay, 250L, "frame repeat delay");
        Near(d.Intensity, 0.4f, "frame intensity");
        Near(d.Dropoff, 0.6f, "frame dropoff");
        Eq(d.Direction, ShimmerDirection.TopToBottom, "frame direction");
        Eq(d.Shape, ShimmerShape.Radial, "frame shape");
        Check(d.UseMask, "frame use_mask");
        Check(!d.AutoStart, "frame auto_start=false");
        Check(d.IsLoading, "frame is_loading");
        Check(d.ReduceMotion, "frame reduce_motion");
        Eq(frame.State, ShimmerState.Loading, "frame initial State=Loading");
        Check(!d.IsStarted, "frame auto_start=false keeps animator stopped after attach");

        var text = root.FindViewById<ShimmerTextView>(Resource.Id.testText)!;
        Eq(text.ShimmerDrawable.Duration, 777L, "textview duration");
        Eq(text.ShimmerDrawable.Direction, ShimmerDirection.RightToLeft, "textview direction");
        Check(text.IsLoading, "textview is_loading");
        Check(text.ShimmerDrawable.IsStarted, "textview animator running after attach");
        Check(!text.ShimmerDrawable.ReduceMotion, "textview reduce_motion=false");

        var image = root.FindViewById<ShimmerImageView>(Resource.Id.testImage)!;
        Eq(image.ShimmerDrawable.Duration, 888L, "imageview duration");
        Near(image.ShimmerDrawable.Intensity, 0.5f, "imageview intensity");
        Check(!image.IsLoading, "imageview is_loading=false");
        Check(!image.ShimmerDrawable.IsStarted, "imageview not animating when not loading");

        Check(root.FindViewById<ShimmerGroup>(Resource.Id.testGroup) != null, "ShimmerGroup inflated");
        Check(root.FindViewById<ShimmerRecyclerView>(Resource.Id.testRecycler) != null, "ShimmerRecyclerView inflated");
    }

    private async Task StateMachine()
    {
        var frame = new ShimmerFrameLayout(_activity);
        var child = new TextView(_activity) { Text = "content" };
        frame.AddView(child);
        _host.AddView(frame, new LinearLayout.LayoutParams(-1, Dp(80)));
        await Task.Delay(200);

        Eq(frame.State, ShimmerState.Content, "programmatic default State=Content");
        Check(!frame.IsLoading, "programmatic default IsLoading=false");

        frame.IsLoading = true;
        Eq(frame.State, ShimmerState.Loading, "first IsLoading=true switches to Loading");
        await Task.Delay(400);
        Check(frame.ShimmerDrawable.IsStarted, "loading animator running");

        frame.SetState(ShimmerState.Content, false);
        Check(!frame.ShimmerDrawable.IsLoading, "Content stops loading");
        Eq(frame.ShimmerDrawable.Alpha, 0, "Content alpha 0");

        frame.SetState(ShimmerState.Loading, true);
        await Task.Delay(50);
        frame.SetState(ShimmerState.Content, true);
        frame.SetState(ShimmerState.Loading, true);
        await Task.Delay(500);
        Check(frame.ShimmerDrawable.IsLoading && frame.ShimmerDrawable.IsStarted, "rapid Loading->Content->Loading keeps sweep running");
        Eq(frame.ShimmerDrawable.Alpha, 255, "alpha back to 255 after interrupted fade");

        child.Visibility = ViewStates.Invisible;
        bool retried = false;
        frame.ShowError("boom", "Retry", () => retried = true);
        Eq(frame.State, ShimmerState.Error, "ShowError -> Error");
        Eq(child.Visibility, ViewStates.Gone, "content hidden in Error");
        await Task.Delay(400);
        var retryBtn = FindFirst<Button>(frame);
        Check(retryBtn != null, "error view has retry button");
        retryBtn?.PerformClick();
        Eq(frame.State, ShimmerState.Loading, "retry returns to Loading");
        Check(retried, "retry callback invoked");
        Eq(child.Visibility, ViewStates.Invisible, "content's original visibility (Invisible) restored after Error");

        frame.SetState(ShimmerState.Content, false);
        try
        {
            frame.SetState((ShimmerState)99);
            Check(false, "invalid state rejected");
        }
        catch (ArgumentOutOfRangeException)
        {
            Check(true, "invalid state rejected");
        }
    }

    private static T? FindFirst<T>(ViewGroup root) where T : View
    {
        for (int i = 0; i < root.ChildCount; i++)
        {
            var c = root.GetChildAt(i);
            if (c is T t) return t;
            if (c is ViewGroup g && FindFirst<T>(g) is { } found) return found;
        }
        return null;
    }

    private async Task Lifecycle()
    {
        var frame = new ShimmerFrameLayout(_activity);
        frame.ShimmerDrawable.ReduceMotion = false;
        _host.AddView(frame, new LinearLayout.LayoutParams(-1, Dp(60)));
        frame.IsLoading = true;
        await Task.Delay(400);
        var d = frame.ShimmerDrawable;
        Check(d.IsStarted, "running when loading and attached");

        frame.Pause();
        Check(!d.IsStarted, "Pause stops sweep");
        Eq(frame.State, ShimmerState.Loading, "Pause keeps State");
        frame.Resume();
        Check(d.IsStarted, "Resume restarts sweep");

        frame.Visibility = ViewStates.Gone;
        await Task.Delay(100);
        Check(!d.IsStarted, "Gone visibility pauses sweep");
        frame.Visibility = ViewStates.Visible;
        await Task.Delay(100);
        Check(d.IsStarted, "Visible again resumes sweep");

        frame.OnWindowFocusChanged(false);
        Check(!d.IsStarted, "frame window focus loss pauses sweep");
        frame.OnWindowFocusChanged(true);
        Check(d.IsStarted, "frame window focus regain resumes sweep");

        var tv = new ShimmerTextView(_activity) { Text = "x", IsLoading = true };
        var iv = new ShimmerImageView(_activity) { IsLoading = true };
        _host.AddView(tv, new LinearLayout.LayoutParams(-1, Dp(30)));
        _host.AddView(iv, new LinearLayout.LayoutParams(Dp(40), Dp(40)));
        await Task.Delay(300);
        Check(tv.ShimmerDrawable.IsStarted && iv.ShimmerDrawable.IsStarted, "text/image views sweep when attached+loading");
        tv.OnWindowFocusChanged(false);
        iv.OnWindowFocusChanged(false);
        Check(!tv.ShimmerDrawable.IsStarted && !iv.ShimmerDrawable.IsStarted, "text/image views pause on focus loss");
        tv.OnWindowFocusChanged(true);
        iv.OnWindowFocusChanged(true);
        Check(tv.ShimmerDrawable.IsStarted && iv.ShimmerDrawable.IsStarted, "text/image views resume on focus regain");

        // Changing a timing property while paused must not restart the animator.
        frame.Pause();
        d.Duration = 500;
        Check(!d.IsStarted, "timing change while paused does not restart animator");
        frame.Resume();

        // Detached frames should not animate.
        _host.RemoveView(frame);
        await Task.Delay(100);
        Check(!d.IsStarted, "detached frame stops sweeping");
    }

    private async Task GroupClock()
    {
        var root = _activity.LayoutInflater.Inflate(Resource.Layout.test_widgets, _host, false)!;
        _host.AddView(root);
        await Task.Delay(600);

        var group = root.FindViewById<ShimmerGroup>(Resource.Id.testGroup)!;
        var a = root.FindViewById<ShimmerFrameLayout>(Resource.Id.testGroupChildA)!;
        var b = root.FindViewById<ShimmerFrameLayout>(Resource.Id.testGroupChildB)!;
        var nested = root.FindViewById<LinearLayout>(Resource.Id.testGroupNested)!;

        Check(group.IsClockRunning, "group clock runs with loading children");
        Check(a.ShimmerDrawable.IsExternallyDriven && b.ShimmerDrawable.IsExternallyDriven, "children (incl. nested) driven by group clock");
        Check(!a.ShimmerDrawable.IsStarted, "externally driven child's own animator stopped");

        a.SetState(ShimmerState.Content, false);
        Check(group.IsClockRunning, "clock still runs while one child loads");
        b.SetState(ShimmerState.Content, false);
        Check(!group.IsClockRunning, "clock stops when nothing is loading");

        a.SetState(ShimmerState.Loading, false);
        Check(group.IsClockRunning, "clock restarts when a child starts loading");

        a.Pause();
        Check(!group.IsClockRunning, "group clock stops when last loading child is paused");
        a.Resume();
        Check(group.IsClockRunning, "group clock resumes when paused child resumes");
        a.Visibility = ViewStates.Gone;
        Check(!group.IsClockRunning, "group clock stops when last loading child is hidden");
        a.Visibility = ViewStates.Visible;
        Check(group.IsClockRunning, "group clock resumes when loading child is shown");

        group.OnWindowFocusChanged(false);
        Check(!group.IsClockRunning, "group clock pauses on window focus loss");
        group.OnWindowFocusChanged(true);
        Check(group.IsClockRunning, "group clock resumes on focus regain");

        var added = new ShimmerFrameLayout(_activity);
        added.ShimmerDrawable.ReduceMotion = false;
        nested.AddView(added, new LinearLayout.LayoutParams(-1, Dp(30)));
        added.IsLoading = true;
        await Task.Delay(400);
        Check(added.ShimmerDrawable.IsExternallyDriven, "child added to nested container joins group clock");

        nested.RemoveView(added);
        await Task.Delay(400);
        Check(!added.ShimmerDrawable.IsExternallyDriven, "child removed from nested container leaves group clock");

        var outerFrame = new ShimmerFrameLayout(_activity);
        var innerFrame = new ShimmerFrameLayout(_activity);
        outerFrame.AddView(innerFrame, new FrameLayout.LayoutParams(-1, Dp(30)));
        nested.AddView(outerFrame, new LinearLayout.LayoutParams(-1, Dp(30)));
        outerFrame.IsLoading = true;
        innerFrame.IsLoading = true;
        await Task.Delay(400);
        Check(outerFrame.ShimmerDrawable.IsExternallyDriven && innerFrame.ShimmerDrawable.IsExternallyDriven,
            "shimmer frames nested inside shimmer frames share the group clock");
        nested.RemoveView(outerFrame);
        Check(!outerFrame.ShimmerDrawable.IsExternallyDriven && !innerFrame.ShimmerDrawable.IsExternallyDriven,
            "removing a shimmer frame releases its nested shimmer descendants");

        b.SetState(ShimmerState.Loading, false);
        await Task.Delay(300);
        Check(b.ShimmerDrawable.IsExternallyDriven, "nested child B driven again");
        group.RemoveView(nested);
        Check(!b.ShimmerDrawable.IsExternallyDriven, "removing nested subtree releases its shimmers");

        a.SetState(ShimmerState.Content, false);
        Check(!group.IsClockRunning, "clock stops after last loading child leaves");

        group.Duration = 2000;
        group.RepeatDelay = 500;
        Eq(group.Duration, 2000L, "group Duration settable");
        Eq(group.RepeatDelay, 500L, "group RepeatDelay settable");
        a.SetState(ShimmerState.Loading, false);
        Check(group.IsClockRunning, "clock runs again after Duration/RepeatDelay reset");
    }

    private ShimmerGroup MakeGroup(int childCount, bool shared, out List<ShimmerFrameLayout> kids)
    {
        var group = new ShimmerGroup(_activity) { Orientation = Orientation.Vertical };
        kids = new List<ShimmerFrameLayout>();
        for (int i = 0; i < childCount; i++)
        {
            var f = new ShimmerFrameLayout(_activity);
            f.ShimmerDrawable.ReduceMotion = false;
            kids.Add(f);
            group.AddView(f, new LinearLayout.LayoutParams(Dp(200), Dp(50)));
            f.IsLoading = true;
        }
        group.UseSharedShader = shared;
        return group;
    }

    private async Task SharedShader()
    {
        var group = MakeGroup(3, true, out var kids);
        _host.AddView(group, new LinearLayout.LayoutParams(-2, -2));
        await Task.Delay(600);

        Check(kids.All(k => k.ShimmerDrawable.IsUsingSharedShader), "identical children all use the shared shader");

        kids[0].Pause();
        float frozen = kids[0].ShimmerDrawable.Progress;
        await Task.Delay(150);
        Check(group.IsClockRunning, "other visible shared children keep clock running");
        Near(kids[0].ShimmerDrawable.Progress, frozen, "paused shared child retains progress");
        Check(!kids[0].ShimmerDrawable.IsUsingSharedShader, "paused child no longer borrows moving shared matrix");
        kids[0].Resume();
        await Task.Delay(150);
        Check(kids[0].ShimmerDrawable.IsUsingSharedShader, "resumed child reuses shared shader");

        // Replacing the reference shader detaches all former borrowers. Unmatched children
        // need a private shader immediately, otherwise their loading overlay disappears.
        kids[0].ShimmerDrawable.Intensity = 0.75f;
        group.RequestLayout();
        await Task.Delay(150);
        Check(!kids[1].ShimmerDrawable.IsUsingSharedShader, "reference change detaches old incompatible borrower");
        using (var image = Bitmap.CreateBitmap(kids[1].Width, kids[1].Height, Bitmap.Config.Argb8888!)!)
        {
            using var canvas = new Canvas(image);
            kids[1].ShimmerDrawable.Draw(canvas);
            Check(((uint)image.GetPixel(kids[1].Width / 2, kids[1].Height / 2) >> 24) != 0,
                "former borrower renders its own shader after replacement");
        }
        kids[0].ShimmerDrawable.Intensity = 0.3f;
        group.RequestLayout();
        await Task.Delay(150);

        // A child with different appearance keeps its own shader.
        kids[1].ShimmerDrawable.Intensity = 0.8f;
        Check(!kids[1].ShimmerDrawable.IsUsingSharedShader, "customizing a child pulls it out of sharing");
        group.RequestLayout();
        await Task.Delay(300);
        Check(!kids[1].ShimmerDrawable.IsUsingSharedShader, "differing child stays independent after resync");
        Check(kids[0].ShimmerDrawable.IsUsingSharedShader && kids[2].ShimmerDrawable.IsUsingSharedShader, "matching children still share");

        // A child with a different size keeps its own shader.
        kids[1].ShimmerDrawable.Intensity = 0.3f;
        kids[2].LayoutParameters = new LinearLayout.LayoutParams(Dp(150), Dp(50));
        group.RequestLayout();
        await Task.Delay(400);
        Check(!kids[2].ShimmerDrawable.IsUsingSharedShader, "different-size child does not share");
        Check(kids[0].ShimmerDrawable.IsUsingSharedShader && kids[1].ShimmerDrawable.IsUsingSharedShader, "same-size children share after appearance restored");

        // Pixel equivalence: shared shader must draw exactly like an own shader.
        group.OnWindowFocusChanged(false);
        var shared = kids[0];
        shared.ShimmerDrawable.Progress = 0.5f;
        var solo = new ShimmerFrameLayout(_activity);
        solo.ShimmerDrawable.ReduceMotion = false;
        solo.Measure(View.MeasureSpec.MakeMeasureSpec(Dp(200), MeasureSpecMode.Exactly), View.MeasureSpec.MakeMeasureSpec(Dp(50), MeasureSpecMode.Exactly));
        solo.Layout(0, 0, Dp(200), Dp(50));
        solo.SetState(ShimmerState.Loading, false);
        solo.ShimmerDrawable.IsExternallyDriven = true;
        solo.ShimmerDrawable.Progress = 0.5f;
        Check(!solo.ShimmerDrawable.IsUsingSharedShader, "standalone frame owns its shader");

        using var bmpA = Bitmap.CreateBitmap(Dp(200), Dp(50), Bitmap.Config.Argb8888!)!;
        using var bmpB = Bitmap.CreateBitmap(Dp(200), Dp(50), Bitmap.Config.Argb8888!)!;
        using (var ca = new Canvas(bmpA)) shared.Draw(ca);
        using (var cb = new Canvas(bmpB)) solo.Draw(cb);
        Check(bmpA.SameAs(bmpB), "shared-shader rendering is pixel-identical to own-shader rendering");
        group.OnWindowFocusChanged(true);

        group.UseSharedShader = false;
        Check(kids.All(k => !k.ShimmerDrawable.IsUsingSharedShader), "UseSharedShader=false releases all children");
        Check(kids.All(k => k.ShimmerDrawable.IsLoading), "children still loading after release");

        group.UseSharedShader = true;
        await Task.Delay(300);
        group.RequestLayout();
        await Task.Delay(300);
        Check(kids[0].ShimmerDrawable.IsUsingSharedShader, "re-enabling shared shader re-shares");

        // Removing a child from a sharing group hands it back its own shader and drawable stays drawable.
        var removed = kids[0];
        group.RemoveView(removed);
        Check(!removed.ShimmerDrawable.IsUsingSharedShader, "removed child regains own shader");
        using var bmpC = Bitmap.CreateBitmap(Dp(200), Dp(50), Bitmap.Config.Argb8888!)!;
        using (var cc = new Canvas(bmpC)) removed.Draw(cc);
        Check(true, "removed child still draws");

        _host.RemoveView(group);
        group.Dispose();
        Check(true, "group with shared shader disposes cleanly");
    }

    private async Task Stagger()
    {
        var group = MakeGroup(3, true, out var kids);
        group.StaggerDelay = -10;
        Eq(group.StaggerDelay, 0L, "negative StaggerDelay clamped to 0");
        group.Duration = 1000;
        group.StaggerDelay = 200;
        _host.AddView(group, new LinearLayout.LayoutParams(-2, -2));
        await Task.Delay(600);

        Check(group.IsClockRunning, "staggered group clock runs");
        Check(kids.All(k => !k.ShimmerDrawable.IsUsingSharedShader), "stagger disables the shared shader");
        // All children are written in the same tick, so their offsets are exact.
        for (int i = 1; i < kids.Count; i++)
        {
            float gap = (kids[i - 1].ShimmerDrawable.Progress - kids[i].ShimmerDrawable.Progress + 1f) % 1f;
            Near(gap, 0.2f, $"child {i} runs one stagger step behind child {i - 1}");
        }

        group.StaggerDelay = 0;
        await Task.Delay(100);
        Check(kids.All(k => k.ShimmerDrawable.IsUsingSharedShader), "clearing stagger restores the shared shader");
        Near(kids[0].ShimmerDrawable.Progress, kids[2].ShimmerDrawable.Progress, "clearing stagger re-syncs children");
    }

    // Draws a loading frame at a fixed progress with a black base and white highlight, angle 0,
    // and returns the x (in px) of the brightest column along the middle row.
    private static int HighlightX(ShimmerFrameLayout frame, float progress)
    {
        var d = frame.ShimmerDrawable;
        d.BaseColor = Color.Black;
        d.HighlightColor = Color.White;
        d.Angle = 0f;
        d.ReduceMotion = false;
        frame.SetState(ShimmerState.Loading, false);
        d.IsExternallyDriven = true;
        d.Progress = progress;
        using var bmp = Bitmap.CreateBitmap(frame.Width, frame.Height, Bitmap.Config.Argb8888!)!;
        using (var c = new Canvas(bmp)) frame.Draw(c);
        int best = 0, bestX = -1;
        for (int x = 0; x < bmp.Width; x++)
        {
            int r = Color.GetRedComponent(bmp.GetPixel(x, bmp.Height / 2));
            if (r > best) { best = r; bestX = x; }
        }
        return bestX;
    }

    private async Task AttrsRtlScroll()
    {
        var root = _activity.LayoutInflater.Inflate(Resource.Layout.test_attrs, _host, false)!;
        _host.AddView(root);
        await Task.Delay(600);

        // ShimmerGroup XML attributes.
        var group = root.FindViewById<ShimmerGroup>(Resource.Id.attrGroup)!;
        Eq(group.Duration, 1500L, "group shimmer_duration");
        Eq(group.RepeatDelay, 100L, "group shimmer_repeat_delay");
        Eq(group.StaggerDelay, 120L, "group shimmer_stagger_delay");
        Check(group.UseSharedShader, "group shimmer_use_shared_shader");
        Check(group.IsClockRunning, "XML-configured group clock runs");

        // shimmer_auto_skeleton applies to XML children once inflation finishes.
        var skeleton = root.FindViewById<ShimmerFrameLayout>(Resource.Id.attrSkeleton)!;
        var skeletonText = root.FindViewById<TextView>(Resource.Id.attrSkeletonText)!;
        Check(skeletonText.Background is GradientDrawable, "shimmer_auto_skeleton skeletonizes XML children");
        Eq(skeletonText.CurrentTextColor, 0, "shimmer_auto_skeleton hides text");
        Check(skeleton.ShimmerDrawable.UseMask && skeleton.ShimmerDrawable.MaskUsesBaseColor, "auto skeleton renders in mask+base mode");
        skeleton.SetState(ShimmerState.Content, false);
        Check(skeletonText.Background == null, "auto skeleton restores XML child background");
        Eq(skeletonText.CurrentTextColor, unchecked((int)0xFF000000), "auto skeleton restores XML child text color");
        Check(!skeleton.ShimmerDrawable.UseMask, "auto skeleton restores mask mode from XML");

        // shimmer_mask_uses_base_color.
        var maskBase = root.FindViewById<ShimmerFrameLayout>(Resource.Id.attrMaskBase)!;
        Check(maskBase.ShimmerDrawable.UseMask && maskBase.ShimmerDrawable.MaskUsesBaseColor, "shimmer_mask_uses_base_color");

        // RTL-aware directions.
        var rtl = root.FindViewById<ShimmerFrameLayout>(Resource.Id.attrRtl)!;
        var ltrEnd = root.FindViewById<ShimmerFrameLayout>(Resource.Id.attrLtrEnd)!;
        Eq(rtl.ShimmerDrawable.Direction, ShimmerDirection.StartToEnd, "shimmer_direction start_to_end parsed");
        Eq(ltrEnd.ShimmerDrawable.Direction, ShimmerDirection.EndToStart, "shimmer_direction end_to_start parsed");
        Eq(rtl.ShimmerDrawable.ResolvedDirection, ShimmerDirection.RightToLeft, "start_to_end in RTL resolves to RightToLeft");
        Eq(ltrEnd.ShimmerDrawable.ResolvedDirection, ShimmerDirection.RightToLeft, "end_to_start in LTR resolves to RightToLeft");

        // Progress 0.375 puts an LTR highlight at 25% of the width (0.5 is the center); an RTL
        // sweep mirrors it to 75%.
        int w = rtl.Width;
        int rtlX = HighlightX(rtl, 0.375f);
        Check(Math.Abs(rtlX - w * 3 / 4) <= w / 20, "RTL start_to_end highlight drawn from the right", $"(x={rtlX}, width={w})");

        rtl.LayoutDirection = Android.Views.LayoutDirection.Ltr;
        await Task.Delay(200);
        Eq(rtl.ShimmerDrawable.ResolvedDirection, ShimmerDirection.LeftToRight, "switching layout to LTR flips start_to_end");
        int ltrX = HighlightX(rtl, 0.375f);
        Check(Math.Abs(ltrX - w / 4) <= w / 20, "LTR start_to_end highlight drawn from the left", $"(x={ltrX}, width={w})");

        var plain = new ShimmerDrawable { Direction = ShimmerDirection.StartToEnd };
        Eq(plain.ResolvedDirection, ShimmerDirection.LeftToRight, "standalone drawable defaults to LTR");
        plain.SetLayoutDirection(Android.Views.LayoutDirection.Rtl);
        Eq(plain.ResolvedDirection, ShimmerDirection.RightToLeft, "SetLayoutDirection(Rtl) flips standalone drawable");
        plain.Direction = ShimmerDirection.LeftToRight;
        Eq(plain.ResolvedDirection, ShimmerDirection.LeftToRight, "absolute directions ignore RTL");
        plain.Dispose();

        // Scrolled views keep the shimmer on the visible area.
        foreach (bool mask in new[] { false, true })
        {
            var text = new ShimmerTextView(_activity) { Text = mask ? "mask" : "" };
            var d = text.ShimmerDrawable;
            d.BaseColor = Color.Black;
            d.HighlightColor = Color.White;
            d.Angle = 0f;
            d.ReduceMotion = false;
            d.MaskUsesBaseColor = true;
            d.UseMask = mask;
            text.SetBackgroundColor(Color.Gray);
            text.Measure(View.MeasureSpec.MakeMeasureSpec(200, MeasureSpecMode.Exactly), View.MeasureSpec.MakeMeasureSpec(40, MeasureSpecMode.Exactly));
            text.Layout(0, 0, 200, 40);
            text.IsLoading = true;
            d.IsExternallyDriven = true;
            d.Progress = 0.5f;
            text.ScrollTo(60, 0);

            using var bmp = Bitmap.CreateBitmap(200, 40, Bitmap.Config.Argb8888!)!;
            using (var c = new Canvas(bmp))
            {
                // A parent draws a scrolled child with the canvas shifted by -ScrollX.
                c.Translate(-60, 0);
                text.Draw(c);
            }
            Check(Color.GetRedComponent(bmp.GetPixel(100, 20)) > 200, $"scrolled view (mask={mask}): highlight stays centered");
            Check(Color.GetRedComponent(bmp.GetPixel(4, 20)) < 60, $"scrolled view (mask={mask}): base color at the left edge");
            text.Dispose();
        }
    }

    private async Task AutoSkeleton()
    {
        var frame = (ShimmerFrameLayout)_activity.LayoutInflater.Inflate(Resource.Layout.sample_autoskeleton, _host, false)!;
        _host.AddView(frame);
        await Task.Delay(300);

        var title = frame.FindViewById<TextView>(Resource.Id.autoTitle)!;
        var image = frame.FindViewById<ImageView>(Resource.Id.autoImage)!;
        var originalTitleBg = title.Background;
        int originalTitleColor = title.CurrentTextColor;
        var originalImage = image.Drawable;
        Check(originalImage != null, "precondition: image has a drawable");

        frame.AutoSkeleton();
        Eq(frame.State, ShimmerState.Content, "AutoSkeleton does nothing visible outside Loading");
        Check(title.Background == originalTitleBg, "no skeleton applied in Content state");

        for (int cycle = 1; cycle <= 2; cycle++)
        {
            frame.SetState(ShimmerState.Loading, false);
            await Task.Delay(200);
            Check(title.Background is GradientDrawable, $"cycle {cycle}: text gets rounded placeholder background");
            Eq(title.CurrentTextColor, 0, $"cycle {cycle}: real text hidden");
            Check(image.Drawable == null && image.Background is GradientDrawable, $"cycle {cycle}: image replaced by placeholder");
            Check(frame.ShimmerDrawable.UseMask, $"cycle {cycle}: skeleton renders in mask mode");

            // Pixel check: the bar is visible and the empty area around it is left untouched.
            using (var bmp = Bitmap.CreateBitmap(frame.Width, frame.Height, Bitmap.Config.Argb8888!)!)
            using (var canvas = new Canvas(bmp))
            {
                frame.Draw(canvas);
                int barX = title.Left + title.Width / 2, barY = title.Top + title.Height / 2;
                var parentOffset = (View)title.Parent!;
                barX += parentOffset.Left + ((View)parentOffset.Parent!).Left;
                barY += parentOffset.Top + ((View)parentOffset.Parent!).Top;
                Check(bmp.GetPixel(barX, barY) != 0, $"cycle {cycle}: placeholder bar is visible");
                Check(bmp.GetPixel(frame.Width - 4, frame.Height - 4) == 0, $"cycle {cycle}: area outside bars stays transparent");
            }

            frame.SetState(ShimmerState.Content, false);
            Check(title.Background == originalTitleBg, $"cycle {cycle}: text background restored");
            Eq(title.CurrentTextColor, originalTitleColor, $"cycle {cycle}: text color restored");
            Check(image.Drawable == originalImage, $"cycle {cycle}: image restored");
            Check(!frame.ShimmerDrawable.UseMask, $"cycle {cycle}: mask mode restored");
        }

        frame.SetState(ShimmerState.Loading, false);
        frame.SetState(ShimmerState.Error, false);
        Check(title.Background == originalTitleBg && title.CurrentTextColor == originalTitleColor, "leaving Loading via Error restores content styling");
        frame.SetState(ShimmerState.Loading, false);
        await Task.Delay(200);
        Check(title.Background is GradientDrawable, "skeleton re-applied after Error -> Loading");

        // Mutating the same ShimmerSkeletonOptions instance refreshes the skeleton, and DisableAutoSkeleton restores it.
        var opts = new ShimmerSkeletonOptions { CornerRadiusDp = 4f, CircleForSquareImages = false };
        frame.AutoSkeleton(opts);
        var firstBg = title.Background;
        opts.CornerRadiusDp = 12f;
        frame.AutoSkeleton(opts);
        Check(!ReferenceEquals(title.Background, firstBg), "mutating ShimmerSkeletonOptions refreshes active skeleton");

        ShimmerFrameLayout.SetAutoSkeletonSkip(title, true);
        Check(ShimmerFrameLayout.IsAutoSkeletonSkipped(title), "SetAutoSkeletonSkip marks view");
        frame.DisableAutoSkeleton();
        Check(title.Background == originalTitleBg && title.CurrentTextColor == originalTitleColor, "DisableAutoSkeleton restores content while still Loading");
        ShimmerFrameLayout.SetAutoSkeletonSkip(title, false);
    }

    private class RealAdapter : RecyclerView.Adapter
    {
        public override int ItemCount => 3;
        public override void OnBindViewHolder(RecyclerView.ViewHolder holder, int position) { }
        public override RecyclerView.ViewHolder OnCreateViewHolder(ViewGroup parent, int viewType)
            => new Holder(new View(parent.Context));
        private class Holder : RecyclerView.ViewHolder { public Holder(View v) : base(v) { } }
    }

    private async Task RecyclerViewTests()
    {
        var rv = new ShimmerRecyclerView(_activity);
        rv.SetLayoutManager(new LinearLayoutManager(_activity));
        _host.AddView(rv, new LinearLayout.LayoutParams(-1, Dp(200)));

        rv.HideLoading();
        Check(rv.GetAdapter() == null, "HideLoading with nothing shown is a no-op");

        rv.ShowLoading(Resource.Layout.sample_card, 4);
        await Task.Delay(500);
        Eq(rv.GetAdapter()!.ItemCount, 4, "ShowLoading installs placeholder adapter");
        Check(rv.ChildCount > 0, "placeholder rows inflated");
        rv.HideLoading();
        Check(rv.GetAdapter() == null, "HideLoading with no original adapter clears adapter");

        var real = new RealAdapter();
        rv.SetAdapter(real);
        rv.ShowLoading(Resource.Layout.sample_card, 2);
        rv.HideLoading();
        Check(ReferenceEquals(rv.GetAdapter(), real), "HideLoading restores original adapter");

        var real2 = new RealAdapter();
        rv.ShowLoading(Resource.Layout.sample_card, 2);
        rv.SetAdapter(real2);
        rv.HideLoading();
        Check(ReferenceEquals(rv.GetAdapter(), real2), "real adapter set before HideLoading is preserved");

        rv.ShowLoading(Resource.Layout.sample_card, 2);
        rv.ShowLoading(Resource.Layout.sample_card, 3);
        rv.HideLoading();
        Check(ReferenceEquals(rv.GetAdapter(), real2), "double ShowLoading still restores the true original");

        rv.UseSharedShader = true;
        rv.ShowLoading(ctx => ShimmerPresets.CreateMediaRow(ctx, lineCount: 2), 3);
        await Task.Delay(300);
        Check(rv.IsLoading, "factory ShowLoading sets IsLoading");
        Eq(rv.GetAdapter()!.ItemCount, 3, "factory ShowLoading installs placeholder adapter");
        var visibleFrames = Enumerable.Range(0, rv.ChildCount)
            .Select(i => rv.GetChildAt(i)).OfType<ShimmerFrameLayout>().ToArray();
        Check(visibleFrames.Length > 0 && rv.IsClockRunning, "visible placeholder rows drive recycler clock");
        Check(visibleFrames.All(f => f.ShimmerDrawable.IsUsingSharedShader), "UseSharedShader shares shader across matching recycler rows");
        rv.Pause();
        Check(!rv.IsClockRunning, "ShimmerRecyclerView.Pause stops shared clock");
        rv.Resume();
        Check(rv.IsClockRunning, "ShimmerRecyclerView.Resume restarts shared clock");
        foreach (var frame in visibleFrames) frame.Pause();
        Check(!rv.IsClockRunning, "all paused recycler placeholders stop clock");
        foreach (var frame in visibleFrames) frame.Resume();
        Check(rv.IsClockRunning, "resumed recycler placeholders restart clock");
        _host.RemoveView(rv);
        Check(!rv.IsClockRunning, "detaching ShimmerRecyclerView stops shared clock immediately");
        _host.AddView(rv, new LinearLayout.LayoutParams(-1, Dp(200)));
        rv.HideLoading();
        Check(!rv.IsLoading, "HideLoading clears IsLoading");
        Check(ReferenceEquals(rv.GetAdapter(), real2), "factory ShowLoading still restores original adapter");

        try { rv.ShowLoading(0); Check(false, "invalid layout id rejected"); }
        catch (ArgumentOutOfRangeException) { Check(true, "invalid layout id rejected"); }
        try { rv.ShowLoading(Resource.Layout.sample_card, -1); Check(false, "negative count rejected"); }
        catch (ArgumentOutOfRangeException) { Check(true, "negative count rejected"); }
        try { rv.ShowLoading((Func<Android.Content.Context, View>)null!); Check(false, "null factory rejected"); }
        catch (ArgumentNullException) { Check(true, "null factory rejected"); }
    }

    private Task Presets()
    {
        var profile = ShimmerPresets.CreateProfile(_activity);
        var post = ShimmerPresets.CreatePost(_activity, 12f);
        var list = ShimmerPresets.CreateList(_activity, 3);
        list.ApplyPalette(ShimmerPalette.Warm);
        Eq(profile.State, ShimmerState.Loading, "CreateProfile starts Loading");
        Eq(post.State, ShimmerState.Loading, "CreatePost starts Loading");
        Eq(list.ChildCount, 3, "CreateList builds requested rows");
        _host.AddView(profile);
        _host.AddView(list);
        _host.AddView(post);

        var comment = ShimmerPresets.CreateComment(_activity, 3);
        var seededComment = ShimmerPresets.CreateComment(_activity, 3, 8f, seed: 42);
        var grid = ShimmerPresets.CreateGrid(_activity, 3, 2);
        var seededGrid = ShimmerPresets.CreateGrid(_activity, 2, 2, 100f, 8f, seed: 12);
        var mediaRow = ShimmerPresets.CreateMediaRow(_activity, 3, 72f, 8f, seed: 7);
        var mediaList = ShimmerPresets.CreateMediaList(_activity, 3, 2, 64f, 8f, seed: 99);
        var chips = ShimmerPresets.CreateChips(_activity, 4);
        Eq(comment.State, ShimmerState.Loading, "CreateComment starts Loading");
        Eq(seededComment.State, ShimmerState.Loading, "seeded CreateComment starts Loading");
        Eq(grid.State, ShimmerState.Loading, "CreateGrid starts Loading");
        Eq(seededGrid.State, ShimmerState.Loading, "seeded CreateGrid starts Loading");
        Eq(mediaRow.State, ShimmerState.Loading, "CreateMediaRow starts Loading");
        Eq(mediaList.ChildCount, 3, "CreateMediaList builds requested rows");
        Eq(chips.State, ShimmerState.Loading, "CreateChips starts Loading");
        var gridRows = (ViewGroup)grid.GetChildAt(0)!;
        Eq(gridRows.ChildCount, 2, "CreateGrid builds requested rows");
        Eq(((ViewGroup)gridRows.GetChildAt(0)!).ChildCount, 3, "CreateGrid builds requested columns");
        _host.AddView(comment);
        _host.AddView(grid);
        _host.AddView(seededGrid);
        _host.AddView(mediaRow);
        _host.AddView(mediaList);
        _host.AddView(chips);
        try { ShimmerPresets.CreateComment(_activity, 0); Check(false, "zero comment lines rejected"); }
        catch (ArgumentOutOfRangeException) { Check(true, "zero comment lines rejected"); }
        try { ShimmerPresets.CreateGrid(_activity, 0); Check(false, "zero grid columns rejected"); }
        catch (ArgumentOutOfRangeException) { Check(true, "zero grid columns rejected"); }
        try { ShimmerPresets.CreateMediaList(_activity, 0, 0); Check(false, "zero media list lineCount rejected even when itemCount=0"); }
        catch (ArgumentOutOfRangeException) { Check(true, "zero media list lineCount rejected even when itemCount=0"); }

        try { ShimmerPresets.CreateList(_activity, -1); Check(false, "negative item count rejected"); }
        catch (ArgumentOutOfRangeException) { Check(true, "negative item count rejected"); }
        try { ShimmerPresets.CreatePost(_activity, float.NaN); Check(false, "NaN corner radius rejected"); }
        catch (ArgumentOutOfRangeException) { Check(true, "NaN corner radius rejected"); }
        return Task.CompletedTask;
    }

    private Task Normalization()
    {
        var d = new ShimmerDrawable();
        d.Intensity = float.NaN;
        Near(d.Intensity, 0.3f, "NaN intensity falls back");
        d.Angle = float.NaN;
        Near(d.Angle, 20f, "NaN angle falls back");
        d.Dropoff = 5f;
        Near(d.Dropoff, 1f, "dropoff clamped to 1");
        d.Intensity = -2f;
        Near(d.Intensity, 0f, "intensity clamped to 0");
        d.Duration = 0;
        Eq(d.Duration, 1L, "duration clamped to >= 1");
        d.RepeatDelay = -5;
        Eq(d.RepeatDelay, 0L, "repeat delay clamped to >= 0");
        d.Progress = float.NaN;
        Near(d.Progress, 0f, "NaN progress becomes 0");
        d.Progress = -1f;
        Near(d.Progress, 0f, "negative progress becomes 0");
        d.SetAlpha(999);
        Eq(d.Alpha, 255, "alpha clamped to 255");
        d.SetAlpha(-4);
        Eq(d.Alpha, 0, "alpha clamped to 0");
        d.Direction = (ShimmerDirection)42;
        Eq(d.Direction, ShimmerDirection.LeftToRight, "invalid direction falls back");
        d.Shape = (ShimmerShape)42;
        Eq(d.Shape, ShimmerShape.Linear, "invalid shape falls back");
        d.Style = (ShimmerStyle)42;
        Eq(d.Style, ShimmerStyle.Sweep, "invalid style falls back");
        d.Style = ShimmerStyle.Wave;
        Eq(d.Style, ShimmerStyle.Wave, "wave style accepted");
        d.ApplyPalette(ShimmerPalette.Cool, isDarkMode: true);
        Check(d.BaseColor != d.HighlightColor, "ApplyPalette sets distinct base and highlight colors");
        try { d.Interpolator = null!; Check(false, "null interpolator rejected"); }
        catch (ArgumentNullException) { Check(true, "null interpolator rejected"); }

        d.IsLoading = true;
        Check(d.IsStarted, "drawable starts when loading");
        d.IsExternallyDriven = true;
        Check(!d.IsStarted, "externally driven stops internal animator");
        d.IsExternallyDriven = false;
        Check(d.IsStarted, "leaving external drive resumes internal animator");
        d.AutoStart = false;
        Check(!d.IsStarted, "AutoStart=false stops animator");
        d.Dispose();
        Check(true, "drawable disposes cleanly");
        return Task.CompletedTask;
    }

    private async Task DrawingSmoke()
    {
        foreach (bool mask in new[] { false, true })
        {
            foreach (var shape in new[] { ShimmerShape.Linear, ShimmerShape.Radial })
            {
                foreach (bool reduce in new[] { false, true })
                {
                    var frame = new ShimmerFrameLayout(_activity);
                    frame.AddView(new TextView(_activity) { Text = "mask me" });
                    var d = frame.ShimmerDrawable;
                    d.UseMask = mask;
                    d.Shape = shape;
                    d.ReduceMotion = reduce;
                    frame.Measure(View.MeasureSpec.MakeMeasureSpec(Dp(200), MeasureSpecMode.Exactly), View.MeasureSpec.MakeMeasureSpec(Dp(60), MeasureSpecMode.Exactly));
                    frame.Layout(0, 0, Dp(200), Dp(60));
                    frame.SetState(ShimmerState.Loading, false);
                    d.IsExternallyDriven = true;
                    d.Progress = 0.4f;
                    using var bmp = Bitmap.CreateBitmap(Dp(200), Dp(60), Bitmap.Config.Argb8888!)!;
                    using var canvas = new Canvas(bmp);
                    frame.Draw(canvas);
                    Check(true, $"draw mask={mask} shape={shape} reduceMotion={reduce}");
                    frame.Dispose();
                }
            }
        }

        // Repeat-delay phase draws nothing.
        var delayed = new ShimmerFrameLayout(_activity);
        delayed.ShimmerDrawable.ReduceMotion = false;
        delayed.Measure(View.MeasureSpec.MakeMeasureSpec(100, MeasureSpecMode.Exactly), View.MeasureSpec.MakeMeasureSpec(40, MeasureSpecMode.Exactly));
        delayed.Layout(0, 0, 100, 40);
        delayed.SetState(ShimmerState.Loading, false);
        delayed.ShimmerDrawable.IsExternallyDriven = true;
        delayed.ShimmerDrawable.Progress = 1.5f;
        using var empty = Bitmap.CreateBitmap(100, 40, Bitmap.Config.Argb8888!)!;
        using (var c = new Canvas(empty)) delayed.Draw(c);
        Check(empty.GetPixel(50, 20) == 0, "repeat-delay phase draws nothing");

        // A drawable whose bounds don't start at 0 still centers the highlight on its bounds.
        using (var offset = new ShimmerDrawable { BaseColor = Color.Black, HighlightColor = Color.White, Angle = 0f })
        {
            offset.SetBounds(100, 0, 200, 40);
            offset.IsExternallyDriven = true;
            offset.Progress = 0.5f;
            using var bmp = Bitmap.CreateBitmap(200, 40, Bitmap.Config.Argb8888!)!;
            using (var c = new Canvas(bmp)) offset.Draw(c);
            Check(Color.GetRedComponent(bmp.GetPixel(150, 20)) > 200, "offset bounds: highlight centered on bounds");
            Check(Color.GetRedComponent(bmp.GetPixel(102, 20)) < 40, "offset bounds: base color at bounds edge");
            Eq(bmp.GetPixel(50, 20), 0, "offset bounds: nothing drawn outside bounds");
        }
        await Task.Delay(1);
    }
}
