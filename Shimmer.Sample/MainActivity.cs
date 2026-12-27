using Android.OS;
using Android.Content;
using Android.Views;
using Android.Widget;
using Google.Android.Material.Button;
using AndroidX.AppCompat.App;
using Shimmer.NET.Widgets;
using AndroidX.RecyclerView.Widget;
using System.Threading.Tasks;
using AlertDialog = AndroidX.AppCompat.App.AlertDialog;
using Shimmer.NET.Drawables;
using Android.Views.Animations;

namespace Shimmer.Sample
{
    [Activity(Label = "Shimmer.NET Dashboard", MainLauncher = true, Theme = "@style/Theme.AppCompat.Light.NoActionBar")]
    public class MainActivity : AppCompatActivity
    {
        protected override void OnCreate(Bundle? savedInstanceState)
        {
            base.OnCreate(savedInstanceState);
            SetContentView(Resource.Layout.activity_main);

            // Gallery Buttons
            SetupButton(Resource.Id.btnProfile, () => ShowSample(Resource.Layout.sample_profile, "Profile Header (Mask Mode)"));
            SetupButton(Resource.Id.btnPost, () => ShowSample(Resource.Layout.sample_post, "Social Media Post"));
            SetupButton(Resource.Id.btnGrid, () => ShowSample(Resource.Layout.sample_grid, "Product Grid"));
            SetupButton(Resource.Id.btnCard, () => ShowSample(Resource.Layout.sample_card, "Standard Card Overlay"));
            SetupButton(Resource.Id.btnSkeleton, () => ShowSample(Resource.Layout.sample_skeleton, "Simple Skeleton"));

            // Advanced: RecyclerView Demo
            SetupButton(Resource.Id.btnListRecyclerView, ShowRecyclerViewDemo);

            // High-End Features
            SetupButton(Resource.Id.btnSyncDemo, ShowSyncDemo);
            SetupButton(Resource.Id.btnStateDemo, ShowStateDemo);
            SetupButton(Resource.Id.btnPresetDemo, ShowPresetDemo);
            SetupButton(Resource.Id.btnRunTest, RunShimmerTest);
            SetupButton(Resource.Id.btnControls, ShowControlPanel);

            // New features
            SetupButton(Resource.Id.btnAutoSkeleton, ShowAutoSkeletonDemo);
            SetupButton(Resource.Id.btnSharedShader, ShowSharedShaderDemo);
            SetupButton(Resource.Id.btnSelfTest, () => RunSelfTest());
            SetupButton(Resource.Id.btnBenchmark, () => StartActivity(new Intent(this, typeof(BenchmarkActivity))));

            // `adb shell am start -n <pkg>/<activity> --ez autotest true` runs the self-test unattended.
            if (savedInstanceState == null)
            {
                if (Intent?.GetBooleanExtra("autotest", false) == true)
                {
                    Window?.DecorView.PostDelayed(() => RunSelfTest(), 800);
                }

                switch (Intent?.GetStringExtra("demo"))
                {
                    case "autoskeleton": Window?.DecorView.PostDelayed(ShowAutoSkeletonDemo, 500); break;
                    case "shared": Window?.DecorView.PostDelayed(ShowSharedShaderDemo, 500); break;
                }
            }
        }

        private bool _selfTestRunning;

        private async void RunSelfTest()
        {
            if (_selfTestRunning) return;
            _selfTestRunning = true;
            try
            {
                var test = new ShimmerSelfTest(this);
                await test.RunAsync();

                var text = new TextView(this) { Text = string.Join("\n", test.Lines.Where(l => !l.StartsWith("PASS")).DefaultIfEmpty("All checks passed.")) };
                text.SetPadding(32, 32, 32, 32);
                var scroll = new ScrollView(this);
                scroll.AddView(text);

                using var builder = new AlertDialog.Builder(this);
                builder.SetTitle($"Self-test: {test.Passed} passed, {test.Failed} failed");
                builder.SetView(scroll);
                builder.SetPositiveButton("Close", (s, e) => { });
                builder.Show();
            }
            finally
            {
                _selfTestRunning = false;
            }
        }

        private void ShowAutoSkeletonDemo()
        {
            var root = new LinearLayout(this) { Orientation = Orientation.Vertical };
            root.SetPadding(32, 32, 32, 32);

            var frame = (ShimmerFrameLayout)LayoutInflater.From(this)!.Inflate(Resource.Layout.sample_autoskeleton, root, false)!;
            frame.AutoSkeleton();
            frame.SetState(ShimmerState.Loading, false);

            var toggle = new Button(this) { Text = "Toggle Loading / Content" };
            toggle.Click += (s, e) => frame.SetState(
                frame.State == ShimmerState.Loading ? ShimmerState.Content : ShimmerState.Loading, true);

            root.AddView(frame);
            root.AddView(toggle);

            using var builder = new AlertDialog.Builder(this);
            builder.SetTitle("AutoSkeleton");
            builder.SetView(root);
            builder.SetPositiveButton("Close", (s, e) => { });
            builder.Show();
        }

        private void ShowSharedShaderDemo()
        {
            var root = new LinearLayout(this) { Orientation = Orientation.Vertical };
            root.SetPadding(32, 32, 32, 32);

            var group = Shimmer.NET.Helpers.ShimmerPresets.CreateList(this, 3);
            group.UseSharedShader = true;

            var status = new TextView(this);
            void RefreshStatus()
            {
                int shared = 0;
                for (int i = 0; i < group.ChildCount; i++)
                {
                    if ((group.GetChildAt(i) as ShimmerFrameLayout)?.ShimmerDrawable.IsUsingSharedShader == true) shared++;
                }
                status.Text = $"Shared shader: {(group.UseSharedShader ? "on" : "off")} | sharing rows: {shared}/{group.ChildCount} | clock running: {group.IsClockRunning}";
            }

            var toggle = new Button(this) { Text = "Toggle UseSharedShader" };
            toggle.Click += (s, e) => { group.UseSharedShader = !group.UseSharedShader; group.RequestLayout(); status.PostDelayed(RefreshStatus, 300); };

            var stop = new Button(this) { Text = "Stop loading (clock should stop)" };
            stop.Click += (s, e) =>
            {
                for (int i = 0; i < group.ChildCount; i++)
                    (group.GetChildAt(i) as ShimmerFrameLayout)?.SetState(ShimmerState.Content, true);
                status.PostDelayed(RefreshStatus, 500);
            };

            var start = new Button(this) { Text = "Start loading again" };
            start.Click += (s, e) =>
            {
                for (int i = 0; i < group.ChildCount; i++)
                    (group.GetChildAt(i) as ShimmerFrameLayout)?.SetState(ShimmerState.Loading, true);
                status.PostDelayed(RefreshStatus, 500);
            };

            root.AddView(status);
            root.AddView(toggle);
            root.AddView(stop);
            root.AddView(start);
            var scroll = new ScrollView(this);
            scroll.AddView(group);
            root.AddView(scroll, new LinearLayout.LayoutParams(-1, 0, 1f));
            status.PostDelayed(RefreshStatus, 700);

            using var builder = new AlertDialog.Builder(this);
            builder.SetTitle("Shared Shader Group");
            builder.SetView(root);
            builder.SetPositiveButton("Close", (s, e) => { });
            builder.Show();
        }
        private void SetupButton(int id, System.Action action)
        {
            var btn = FindViewById<MaterialButton>(id);
            if (btn != null)
            {
                btn.Click += (s, e) => action();
            }
        }

        private void ShowControlPanel()
        {
            var context = this;
            var root = new LinearLayout(context);
            root.Orientation = Orientation.Vertical;
            root.SetPadding(24, 24, 24, 24);

            // Duration SeekBar
            var durationLabel = new TextView(context) { Text = "Duration (ms): 1000" };
            var durationSeek = new SeekBar(context) { Max = 3000, Progress = 1000 };
            durationSeek.ProgressChanged += (s, e) => { durationLabel.Text = $"Duration (ms): {e.Progress}"; };

            // Intensity SeekBar
            var intensityLabel = new TextView(context) { Text = "Intensity: 0.30" };
            var intensitySeek = new SeekBar(context) { Max = 100, Progress = 30 };
            intensitySeek.ProgressChanged += (s, e) => { intensityLabel.Text = $"Intensity: {e.Progress / 100.0:F2}"; };

            // Dropoff SeekBar
            var dropoffLabel = new TextView(context) { Text = "Dropoff: 0.50" };
            var dropoffSeek = new SeekBar(context) { Max = 100, Progress = 50 };
            dropoffSeek.ProgressChanged += (s, e) => { dropoffLabel.Text = $"Dropoff: {e.Progress / 100.0:F2}"; };

            // Direction Spinner
            var directionLabel = new TextView(context) { Text = "Direction:" };
            var directions = new[] { "LeftToRight", "RightToLeft", "TopToBottom", "BottomToTop", "StartToEnd", "EndToStart" };
            var dirSpinner = new Spinner(context);
            dirSpinner.Adapter = new ArrayAdapter<string>(context, Android.Resource.Layout.SimpleSpinnerItem, directions);

            // Shape Spinner
            var shapeLabel = new TextView(context) { Text = "Shape:" };
            var shapes = new[] { "Linear", "Radial" };
            var shapeSpinner = new Spinner(context);
            shapeSpinner.Adapter = new ArrayAdapter<string>(context, Android.Resource.Layout.SimpleSpinnerItem, shapes);

            // Interpolator Spinner
            var interpLabel = new TextView(context) { Text = "Interpolator:" };
            var interps = new[] { "Linear", "AccelerateDecelerate", "Accelerate", "Decelerate", "Bounce" };
            var interpSpinner = new Spinner(context);
            interpSpinner.Adapter = new ArrayAdapter<string>(context, Android.Resource.Layout.SimpleSpinnerItem, interps);

            // Apply Button
            var applyBtn = new Button(context) { Text = "Apply to Main Shimmers" };
            applyBtn.Click += (s, e) =>
            {
                // Gather selections
                int duration = durationSeek.Progress;
                float intensity = intensitySeek.Progress / 100f;
                float dropoff = dropoffSeek.Progress / 100f;
                var dir = (ShimmerDirection)dirSpinner.SelectedItemPosition;
                var shape = (ShimmerShape)shapeSpinner.SelectedItemPosition;

                IInterpolator interpolator = interpSpinner.SelectedItemPosition switch
                {
                    1 => new AccelerateDecelerateInterpolator(),
                    2 => new AccelerateInterpolator(),
                    3 => new DecelerateInterpolator(),
                    4 => new BounceInterpolator(),
                    _ => new LinearInterpolator(),
                };

                // Apply to all ShimmerFrameLayout instances in the root view
                var rootView = FindViewById<ViewGroup>(Android.Resource.Id.Content)?.GetChildAt(0) as ViewGroup;
                if (rootView != null) ApplyToShimmers(rootView, duration, intensity, dropoff, dir, shape, interpolator);
            };

            root.AddView(durationLabel);
            root.AddView(durationSeek);
            root.AddView(intensityLabel);
            root.AddView(intensitySeek);
            root.AddView(dropoffLabel);
            root.AddView(dropoffSeek);
            root.AddView(directionLabel);
            root.AddView(dirSpinner);
            root.AddView(shapeLabel);
            root.AddView(shapeSpinner);
            root.AddView(interpLabel);
            root.AddView(interpSpinner);
            root.AddView(applyBtn);

            using var dialogBuilder = new AlertDialog.Builder(context);
            dialogBuilder.SetTitle("Shimmer Control Panel");
            dialogBuilder.SetView(root);
            dialogBuilder.SetPositiveButton("Close", (s, e) => { });
            dialogBuilder.Show();
        }

        private void ApplyToShimmers(ViewGroup root, int duration, float intensity, float dropoff, ShimmerDirection direction, ShimmerShape shape, IInterpolator interpolator)
        {
            for (int i = 0; i < root.ChildCount; i++)
            {
                var child = root.GetChildAt(i);
                if (child is ShimmerFrameLayout sfl)
                {
                    sfl.ShimmerDrawable.Duration = duration;
                    sfl.ShimmerDrawable.Intensity = intensity;
                    sfl.ShimmerDrawable.Dropoff = dropoff;
                    sfl.ShimmerDrawable.Interpolator = interpolator;
                    sfl.ShimmerDrawable.Direction = direction;
                    sfl.ShimmerDrawable.Shape = shape;
                    sfl.IsLoading = true; // ensure animation is running to see effect
                }
                else if (child is ViewGroup vg)
                {
                    ApplyToShimmers(vg, duration, intensity, dropoff, direction, shape, interpolator);
                }
            }
        }


        private void RunShimmerTest()
        {
            // Start all ShimmerFrameLayout instances in the current content view to validate animation/start sequence
            var root = FindViewById<ViewGroup>(Android.Resource.Id.Content)?.GetChildAt(0) as ViewGroup;
            if (root == null) return;
            StartShimmersRecursively(root);
        }

        private void StartShimmersRecursively(ViewGroup root)
        {
            for (int i = 0; i < root.ChildCount; i++)
            {
                var child = root.GetChildAt(i);
                if (child is ShimmerFrameLayout sfl)
                {
                    sfl.IsLoading = true;
                }
                else if (child is ViewGroup vg)
                {
                    StartShimmersRecursively(vg);
                }
            }
        }

        private void ShowSample(int layoutResId, string title)
        {
            if (layoutResId == 0) return;

            var inflater = LayoutInflater.From(this);
            var dialogView = inflater!.Inflate(layoutResId, null);

            using var dialogBuilder = new AlertDialog.Builder(this);
            dialogBuilder.SetTitle(title);
            dialogBuilder.SetView(dialogView);
            dialogBuilder.SetPositiveButton("Done", (s, e) => { });
            dialogBuilder.Show();
        }

        private void ShowSyncDemo()
        {
            var context = this;
            var group = new ShimmerGroup(context) { Orientation = Orientation.Vertical };
            group.SetPadding(40, 40, 40, 40);

            // Add multiple shimmers to show synchronization
            group.AddView(LayoutInflater.From(context)!.Inflate(Resource.Layout.sample_profile, null));
            group.AddView(LayoutInflater.From(context)!.Inflate(Resource.Layout.sample_profile, null));
            group.AddView(LayoutInflater.From(context)!.Inflate(Resource.Layout.sample_profile, null));

            using var dialogBuilder = new AlertDialog.Builder(context);
            dialogBuilder.SetTitle("Synchronized Group Sweep");
            dialogBuilder.SetView(group);
            dialogBuilder.SetPositiveButton("Amazing", (s, e) => { });
            dialogBuilder.Show();
        }

        private async void ShowStateDemo()
        {
            var inflater = LayoutInflater.From(this);
            var container = (ShimmerFrameLayout)inflater!.Inflate(Resource.Layout.sample_card, null)!;

            using var dialogBuilder = new AlertDialog.Builder(this);
            dialogBuilder.SetTitle("State Management Demo");
            dialogBuilder.SetView(container);
            dialogBuilder.SetPositiveButton("Close", (s, e) => { });
            var dialog = dialogBuilder.Show();

            // 1. Initial State: Loading
            container.SetState(ShimmerState.Loading, false);

            // 2. Simulate Network Failure after 1.5 seconds
            await Task.Delay(1500);
            if (dialog?.IsShowing != true || IsFinishing || IsDestroyed) return;

            // 3. Dynamically inject the professional Error View
            container.ShowError(
                message: "Connection lost. Please check your network.",
                retryText: "Try Again",
                onRetry: async () =>
                {
                    // The ShowError method automatically returns the layout to the Loading state.
                    // 4. Simulate Network Success after retrying
                    await Task.Delay(2000);
                    if (dialog.IsShowing != true || IsFinishing || IsDestroyed) return;

                    // 5. Final transition to Content with cross-fade
                    container.SetState(ShimmerState.Content, true);
                });
        }

        private void ShowPresetDemo()
        {
            // Effortless injection of a preset profile skeleton
            var presetView = Shimmer.NET.Helpers.ShimmerPresets.CreateProfile(this);

            using var dialogBuilder = new AlertDialog.Builder(this);
            dialogBuilder.SetTitle("Instant Preset (Code-Behind)");
            dialogBuilder.SetView(presetView);
            dialogBuilder.SetPositiveButton("Cool", (s, e) => { });
            dialogBuilder.Show();
        }

        private async void ShowRecyclerViewDemo()
        {
            // Create a ShimmerRecyclerView dynamically or use a layout
            var recyclerView = new ShimmerRecyclerView(this)
            {
                LayoutParameters = new ViewGroup.LayoutParams(-1, -1)
            };
            recyclerView.SetClipToPadding(false);
            recyclerView.SetPadding(0, 32, 0, 32);
            recyclerView.SetLayoutManager(new LinearLayoutManager(this));

            using var dialogBuilder = new AlertDialog.Builder(this);
            dialogBuilder.SetTitle("RecyclerView Loading Demo");
            dialogBuilder.SetView(recyclerView);
            dialogBuilder.SetPositiveButton("Close", (s, e) => { });
            var dialog = dialogBuilder.Create();
            if (dialog == null) return;

            dialog.Show();

            // Start Shimmering
            recyclerView.ShowLoading(Resource.Layout.sample_card, 5);

            // Simulate Data Load
            await Task.Delay(2500);
            if (!dialog.IsShowing || IsFinishing || IsDestroyed) return;

            // Hide Shimmer and set real adapter
            recyclerView.SetAdapter(new DemoRealDataAdapter());
            recyclerView.HideLoading();
        }

        private class DemoRealDataAdapter : RecyclerView.Adapter 
        {
            public override int ItemCount => 20;
            public override void OnBindViewHolder(RecyclerView.ViewHolder holder, int position)
            {
                var text = holder.ItemView.FindViewById<TextView>(Android.Resource.Id.Text1);
                if (text != null) text.Text = $"Real Data Item #{position + 1}";
            }

            public override RecyclerView.ViewHolder OnCreateViewHolder(ViewGroup parent, int viewType)
            {
                var view = LayoutInflater.From(parent.Context)!.Inflate(Android.Resource.Layout.SimpleListItem1, parent, false);
                return new DemoViewHolder(view!);
            }

            private class DemoViewHolder : RecyclerView.ViewHolder 
            { 
                public DemoViewHolder(View v) : base(v) { } 
            } 
        }
    }
}
