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
        View? skeletonRoot = PreviewHost?.Skeleton is ShimmerGroupView group ? group.Content : PreviewHost?.Skeleton;
        if (skeletonRoot is Layout layout)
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
            await Task.Delay(300);
            Check(Avatar.Handler is AndroidSkeletonHandler, "native MAUI skeleton handler");
            Check(CardGroup.Handler is AndroidShimmerGroupHandler, "native MAUI group handler");
            Check(Avatar.InputTransparent, "decorative input transparency");
            var systemEnabled = OperatingSystem.IsAndroidVersionAtLeast(26)
                ? ValueAnimator.AreAnimatorsEnabled()
                : Settings.Global.GetFloat(Android.App.Application.Context.ContentResolver!,
                    Settings.Global.AnimatorDurationScale, 1f) != 0f;
            Check(CardGroup.IsClockRunning == systemEnabled, "synchronized group clock running / OS reduced motion");
            Check(Avatar.IsAnimating == systemEnabled, "group-driven skeleton reports IsAnimating accurately");
            Check(SweepBlock.IsAnimating == systemEnabled, "standalone SweepBlock with RepeatDelay animates");
            ReduceSwitch.IsToggled = true;
            await Task.Delay(250);
            Check(!CardGroup.IsClockRunning, "forced reduced motion stops shared group clock");
            Check(!Avatar.IsAnimating, "forced reduced motion stops skeleton");
            ReduceSwitch.IsToggled = false;
            await Task.Delay(250);
            Check(CardGroup.IsClockRunning == systemEnabled, "clearing reduced motion resumes group clock");
            Check(Avatar.IsAnimating == systemEnabled, "clearing reduced motion resumes skeleton if allowed");
            LoadingSwitch.IsToggled = false;
            await Task.Delay(320);
            Check(!PreviewHost.IsLoading, "compiled XAML loading binding updates");
            Check(!CardGroup.IsClockRunning && !Avatar.IsAnimating, "hidden skeleton stops group clock");
            Check(LoadedPanel.IsVisible, "loaded content's own visible state retained");
            LoadingSwitch.IsToggled = true;
            RtlSwitch.IsToggled = true;
            await Task.Delay(320);
            Check(PreviewHost.IsLoading && ReferenceEquals(PreviewHost.LoadedContent, LoadedPanel), "loading binding restores, loaded view retained");
            Check(Avatar.IsAnimating == systemEnabled, "show skeleton restores animation if allowed");
            Check(Avatar.Handler is AndroidSkeletonHandler handler &&
                  handler.PlatformView.ShimmerDrawable.ResolvedDirection == ShimmerDirection.RightToLeft,
                  "RTL StartToEnd resolves right-to-left");
            PreviewHost.IsVisible = false;
            await Task.Delay(250);
            Check(!CardGroup.IsClockRunning && !Avatar.IsAnimating, "hidden ancestor stops group clock");
            PreviewHost.IsVisible = true;
            await Task.Delay(250);
            Check(CardGroup.IsClockRunning == systemEnabled && Avatar.IsAnimating == systemEnabled, "visible ancestor resumes group clock if allowed");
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
