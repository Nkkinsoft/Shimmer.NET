using Android.Animation;
using Android.Provider;
using Shimmer.NET.Drawables;
using Shimmer.NET.Maui;
using Shimmer.NET.Maui.Handlers;

namespace Shimmer.Maui.Sample;

public partial class MainPage : ContentPage
{
    public MainPage() => InitializeComponent();

    private IEnumerable<SkeletonView> Blocks()
    {
        // Traverse only on explicit user settings changes, never on an animation frame.
        if (PreviewHost?.Skeleton is Layout layout)
        {
            foreach (var child in layout.Children)
            {
                if (child is SkeletonView block) yield return block;
                else if (child is Layout row)
                    foreach (var item in row.Children)
                        if (item is SkeletonView nested) yield return nested;
            }
        }
        if (SweepBlock is not null) yield return SweepBlock;
        if (PulseBlock is not null) yield return PulseBlock;
        if (WaveBlock is not null) yield return WaveBlock;
    }

    private void OnReduce(object? sender, ToggledEventArgs e)
    {
        foreach (var block in Blocks()) block.ReduceMotion = e.Value;
    }

    private void OnRtl(object? sender, ToggledEventArgs e)
    {
        if (PreviewHost is not null)
            PreviewHost.FlowDirection = e.Value ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
    }

    private void OnLoadedButton(object? sender, EventArgs e) => Status.Text = "Loaded content received the tap.";

    private async void OnSelfTest(object? sender, EventArgs e)
    {
        if (!SelfTestButton.IsEnabled) return;
        SelfTestButton.IsEnabled = false;
        int checks = 0;
        var results = new List<string>();
        void Check(bool pass, string label)
        {
            checks++;
            results.Add((pass ? "PASS " : "FAIL ") + label);
        }
        var initialLoading = LoadingSwitch.IsToggled;
        var initialReduce = ReduceSwitch.IsToggled;
        var initialRtl = RtlSwitch.IsToggled;
        try
        {
            LoadingSwitch.IsToggled = true;
            ReduceSwitch.IsToggled = false;
            RtlSwitch.IsToggled = false;
            await Task.Delay(250);
            Check(Avatar.Handler is AndroidSkeletonHandler, "native MAUI handler");
            Check(Avatar.InputTransparent, "decorative input transparency");
            var systemEnabled = OperatingSystem.IsAndroidVersionAtLeast(26)
                ? ValueAnimator.AreAnimatorsEnabled()
                : Settings.Global.GetFloat(Android.App.Application.Context.ContentResolver!,
                    Settings.Global.AnimatorDurationScale, 1f) != 0f;
            Check(Avatar.IsAnimating == systemEnabled, "visible animation / OS reduced motion");
            ReduceSwitch.IsToggled = true;
            await Task.Delay(250);
            Check(!Avatar.IsAnimating, "forced reduced motion stops clock");
            ReduceSwitch.IsToggled = false;
            await Task.Delay(250);
            Check(Avatar.IsAnimating == systemEnabled, "clearing reduced motion resumes if allowed");
            LoadingSwitch.IsToggled = false;
            await Task.Delay(250);
            Check(!PreviewHost.IsLoading, "compiled XAML loading binding updates");
            Check(!Avatar.IsAnimating, "hidden skeleton stops clock");
            Check(LoadedPanel.IsVisible, "loaded content's own visible state retained");
            LoadingSwitch.IsToggled = true;
            RtlSwitch.IsToggled = true;
            await Task.Delay(250);
            Check(PreviewHost.IsLoading && ReferenceEquals(PreviewHost.LoadedContent, LoadedPanel), "loading binding restores, loaded view retained");
            Check(Avatar.IsAnimating == systemEnabled, "show skeleton restores animation if allowed");
            Check(Avatar.Handler is AndroidSkeletonHandler handler &&
                  handler.PlatformView.ShimmerDrawable.ResolvedDirection == ShimmerDirection.RightToLeft,
                  "RTL StartToEnd resolves right-to-left");
            PreviewHost.IsVisible = false;
            await Task.Delay(250);
            Check(!Avatar.IsAnimating, "hidden ancestor stops clock");
            PreviewHost.IsVisible = true;
            await Task.Delay(250);
            Check(Avatar.IsAnimating == systemEnabled, "visible ancestor resumes if allowed");
        }
        catch (Exception ex)
        {
            Check(false, ex.GetType().Name + ": " + ex.Message);
        }
        finally
        {
            PreviewHost.IsVisible = true;
            LoadingSwitch.IsToggled = initialLoading;
            ReduceSwitch.IsToggled = initialReduce;
            RtlSwitch.IsToggled = initialRtl;
            SelfTestButton.IsEnabled = true;
        }
        int passed = results.Count(static line => line.StartsWith("PASS ", StringComparison.Ordinal));
        Status.Text = $"{passed}/{checks} checks passed.\n" + string.Join("\n", results);
    }
}
