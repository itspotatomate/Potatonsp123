using System.Text;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using Android.Provider;
using Android.Runtime;
using Android.Views;
using Android.Widget;
using NxExtractor;
using AUri = Android.Net.Uri;

[assembly: Application(Label = "NX Extractor", LargeHeap = true, AllowBackup = false)]
[assembly: UsesPermission(Name = "android.permission.MANAGE_EXTERNAL_STORAGE")]
[assembly: UsesPermission(Name = "android.permission.WRITE_EXTERNAL_STORAGE", MaxSdkVersion = 28)]

namespace NxExtractorApp;

[Activity(Label = "NX Extractor", MainLauncher = true, Exported = true,
    Theme = "@android:style/Theme.Material.Light.NoActionBar",
    ConfigurationChanges = ConfigChanges.Orientation | ConfigChanges.ScreenSize | ConfigChanges.SmallestScreenSize |
                           ConfigChanges.ScreenLayout | ConfigChanges.KeyboardHidden | ConfigChanges.UiMode)]
public class MainActivity : Activity
{
    private const int ReqProd = 1, ReqTitle = 2, ReqBase = 3, ReqUpdate = 4, ReqDlc = 5;
    private const string Prefs = "nxextractor";

    // Selected inputs (content:// URIs; resolved to paths only when extraction starts).
    private AUri _base, _update;
    private string _baseName, _updateName;
    private readonly List<(AUri uri, string name)> _dlc = new();

    // Views
    private TextView _title, _sectionKeys, _sectionFiles, _fileGuide, _sectionOut, _sectionOpts, _baseLabel, _updateLabel, _dlcLabel, _keysStatus, _accessStatus;
    private Button _langBtn, _prodBtn, _titleBtn, _baseBtn, _updateBtn, _dlcBtn, _clearBtn, _accessBtn, _goBtn;
    private CheckBox _cExe, _cRom, _cNacp, _cDlc;
    private EditText _out;
    private ProgressBar _bar;
    private TextView _log;
    private ScrollView _logScroll;
    private readonly StringBuilder _logBuf = new();
    private string _lastDefaultOut = "";
    private bool _running;

    private string ProdPath => System.IO.Path.Combine(FilesDir!.AbsolutePath, "keys", "prod.keys");
    private string TitleKeysPath => System.IO.Path.Combine(FilesDir!.AbsolutePath, "keys", "title.keys");

    // Strings that only exist in the Android UI (everything shared with the Windows app comes from L).
    private static string S(string en) => en;

    protected override void OnCreate(Bundle savedInstanceState)
    {
        base.OnCreate(savedInstanceState);

        var prefs = GetSharedPreferences(Prefs, FileCreationMode.Private)!;
        string lang = prefs.GetString("lang", null) ?? Java.Util.Locale.Default!.Language!;
        L.Current = lang;

        BuildUi();
        _out.Text = prefs.GetString("out", null) ?? DefaultOut();
        _lastDefaultOut = DefaultOut();
        ApplyTexts();
        RefreshStatus();
    }

    protected override void OnResume()
    {
        base.OnResume();
        // Returning from the "All files access" settings screen: switch the output folder if it was still the default.
        string def = DefaultOut();
        if (_out != null && (_out.Text == _lastDefaultOut || string.IsNullOrWhiteSpace(_out.Text)))
            _out.Text = def;
        _lastDefaultOut = def;
        RefreshStatus();
    }

    // ---------- UI ----------

    private int Dp(int v) => (int)(v * Resources!.DisplayMetrics!.Density + 0.5f);

    private LinearLayout.LayoutParams Lp(int w = ViewGroup.LayoutParams.MatchParent, int h = ViewGroup.LayoutParams.WrapContent, int top = 0)
    {
        var p = new LinearLayout.LayoutParams(w, h);
        p.TopMargin = Dp(top);
        return p;
    }

    private TextView Section(LinearLayout parent)
    {
        var t = new TextView(this) { TextSize = 16 };
        t.SetTypeface(null, Android.Graphics.TypefaceStyle.Bold);
        parent.AddView(t, Lp(top: 18));
        return t;
    }

    private Button AddButton(LinearLayout parent, EventHandler onClick, int top = 6)
    {
        var b = new Button(this);
        b.SetAllCaps(false);
        b.Click += onClick;
        parent.AddView(b, Lp(top: top));
        return b;
    }

    private TextView AddInfo(LinearLayout parent, float size = 13)
    {
        var t = new TextView(this) { TextSize = size };
        parent.AddView(t, Lp(top: 2));
        return t;
    }

    private void BuildUi()
    {
        var root = new LinearLayout(this) { Orientation = Orientation.Vertical };

        _title = new TextView(this) { TextSize = 22 };
        _title.SetTypeface(null, Android.Graphics.TypefaceStyle.Bold);
        root.AddView(_title, Lp());
        _langBtn = AddButton(root, (_, _) => ChooseLanguage(), 4);

        _sectionKeys = Section(root);
        _prodBtn = AddButton(root, (_, _) => Pick(ReqProd));
        _titleBtn = AddButton(root, (_, _) => Pick(ReqTitle));
        _keysStatus = AddInfo(root);

        _sectionFiles = Section(root);
        _fileGuide = AddInfo(root);
        _baseBtn = AddButton(root, (_, _) => Pick(ReqBase));
        _baseLabel = AddInfo(root);
        _updateBtn = AddButton(root, (_, _) => Pick(ReqUpdate));
        _updateLabel = AddInfo(root);
        _dlcBtn = AddButton(root, (_, _) => Pick(ReqDlc, multiple: true));
        _dlcLabel = AddInfo(root);
        _clearBtn = AddButton(root, (_, _) => { _base = _update = null; _baseName = _updateName = null; _dlc.Clear(); RefreshStatus(); });

        _sectionOpts = Section(root);
        _cExe = new CheckBox(this) { Checked = true, Text = "ExeFS" };
        _cRom = new CheckBox(this) { Checked = true, Text = "RomFS" };
        _cNacp = new CheckBox(this) { Checked = true };
        _cDlc = new CheckBox(this) { Checked = true, Text = "DLC RomFS" };
        foreach (var c in new[] { _cExe, _cRom, _cNacp, _cDlc }) root.AddView(c, Lp());

        _sectionOut = Section(root);
        _out = new EditText(this) { InputType = Android.Text.InputTypes.ClassText | Android.Text.InputTypes.TextVariationUri };
        _out.SetSingleLine(true);
        root.AddView(_out, Lp(top: 2));
        _accessStatus = AddInfo(root);
        _accessBtn = AddButton(root, (_, _) => RequestAllFilesAccess());

        _goBtn = AddButton(root, (_, _) => StartExtract(), 18);
        _bar = new ProgressBar(this, null, Android.Resource.Attribute.ProgressBarStyleHorizontal) { Max = AndroidProgress.Max };
        root.AddView(_bar, Lp(top: 10));

        _log = new TextView(this) { TextSize = 11 };
        _log.Typeface = Android.Graphics.Typeface.Monospace;
        _log.SetTextIsSelectable(true);
        _logScroll = new ScrollView(this);
        _logScroll.AddView(_log);
        _logScroll.SetBackgroundColor(Android.Graphics.Color.Argb(18, 0, 0, 0));
        _logScroll.SetPadding(Dp(8), Dp(8), Dp(8), Dp(8));
        root.AddView(_logScroll, Lp(h: Dp(260), top: 8));
        // Let the inner log scroll while the page is also scrolled.
        _logScroll.Touch += (_, e) =>
        {
            _logScroll.Parent?.RequestDisallowInterceptTouchEvent(true);
            e.Handled = false;
        };

        var scroll = new ScrollView(this);
        scroll.SetClipToPadding(false);
        scroll.AddView(root, new ViewGroup.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));
        // Edge-to-edge (forced on newer Android): keep content out from under the system bars.
        scroll.SetOnApplyWindowInsetsListener(new InsetsListener(Dp(16)));
        scroll.SetPadding(Dp(16), Dp(16), Dp(16), Dp(16));
        SetContentView(scroll);
    }

    private sealed class InsetsListener : Java.Lang.Object, View.IOnApplyWindowInsetsListener
    {
        private readonly int _pad;
        public InsetsListener(int pad) { _pad = pad; }

        public WindowInsets OnApplyWindowInsets(View v, WindowInsets insets)
        {
            int l, t, r, b;
            if (OperatingSystem.IsAndroidVersionAtLeast(30))
            {
                var i = insets.GetInsets(WindowInsets.Type.SystemBars() | WindowInsets.Type.DisplayCutout());
                l = i.Left; t = i.Top; r = i.Right; b = i.Bottom;
            }
            else
            {
#pragma warning disable CA1422
                l = insets.SystemWindowInsetLeft; t = insets.SystemWindowInsetTop;
                r = insets.SystemWindowInsetRight; b = insets.SystemWindowInsetBottom;
#pragma warning restore CA1422
            }
            v.SetPadding(l + _pad, t + _pad, r + _pad, b + _pad);
            return insets;
        }
    }

    private void ApplyTexts()
    {
        _title.Text = "NX Extractor";
        _langBtn.Text = "🌐 " + L.CurrentName;
        _sectionKeys.Text = L.T("keys");
        _prodBtn.Text = S("Import prod.keys…");
        _titleBtn.Text = S("Import ") + L.T("titleKeysOpt") + "…";
        _sectionFiles.Text = S("Files (NSP / NSZ / XCI / XCZ / NUP)");
        _fileGuide.Text = L.T("fileGuide");
        _baseBtn.Text = L.T("baseGame") + " — " + L.T("add");
        _updateBtn.Text = L.T("update") + " — " + L.T("add");
        _dlcBtn.Text = L.T("dlc") + " — " + L.T("add");
        _clearBtn.Text = L.T("clearList");
        _sectionOpts.Text = S("Extract");
        _cNacp.Text = L.T("nacpIcons");
        _sectionOut.Text = L.T("output") + " (" + L.T("folder") + ")";
        _accessBtn.Text = S("Grant all-files access (to save in /storage/emulated/0)");
        _goBtn.Text = L.T("extractBtn");
        RefreshStatus();
    }

    private void RefreshStatus()
    {
        if (_keysStatus == null) return;
        _keysStatus.Text = $"prod.keys: {(File.Exists(ProdPath) ? "✓" : "✗")}    title.keys: {(File.Exists(TitleKeysPath) ? "✓" : "–")}";
        _baseLabel.Text = _baseName ?? "–";
        _updateLabel.Text = _updateName ?? "–";
        _dlcLabel.Text = _dlc.Count == 0 ? "–" : string.Join("\n", _dlc.Select(d => d.name));

        bool canAll = OperatingSystem.IsAndroidVersionAtLeast(30);
        bool hasAll = HasAllFilesAccess();
        _accessBtn.Visibility = canAll && !hasAll ? ViewStates.Visible : ViewStates.Gone;
        _accessStatus.Text = hasAll
            ? S("All-files access granted: you can save anywhere on shared storage.")
            : S("Without all-files access, output goes to the app's own folder (Android/data/…), which other apps cannot browse on Android 11+.");
    }

    // ---------- Output folder / permission ----------

    private static bool HasAllFilesAccess() =>
        OperatingSystem.IsAndroidVersionAtLeast(30) && Android.OS.Environment.IsExternalStorageManager;

    private string DefaultOut() => HasAllFilesAccess()
        ? "/storage/emulated/0/NxExtractor"
        : System.IO.Path.Combine(GetExternalFilesDir(null)?.AbsolutePath ?? FilesDir!.AbsolutePath, "extracted");

    private void RequestAllFilesAccess()
    {
        try
        {
            StartActivity(new Intent(Settings.ActionManageAppAllFilesAccessPermission, AUri.Parse("package:" + PackageName)));
        }
        catch
        {
            StartActivity(new Intent(Settings.ActionManageAllFilesAccessPermission));
        }
    }

    // ---------- Language ----------

    private void ChooseLanguage()
    {
        var names = L.Languages.Select(l => l.Name).ToArray();
        new AlertDialog.Builder(this)!
            .SetTitle(L.T("chooseLanguage"))!
            .SetItems(names, (_, e) =>
            {
                L.Current = L.Languages[e.Which].Code;
                GetSharedPreferences(Prefs, FileCreationMode.Private)!.Edit()!.PutString("lang", L.Current)!.Apply();
                ApplyTexts();
            })!
            .Show();
    }

    // ---------- File picking ----------

    private void Pick(int request, bool multiple = false)
    {
        var intent = new Intent(Intent.ActionOpenDocument);
        intent.AddCategory(Intent.CategoryOpenable);
        intent.SetType("*/*");
        if (multiple) intent.PutExtra(Intent.ExtraAllowMultiple, true);
        StartActivityForResult(intent, request);
    }

    protected override void OnActivityResult(int requestCode, Result resultCode, Intent data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        if (resultCode != Result.Ok || data == null) return;

        var uris = new List<AUri>();
        if (data.ClipData != null)
            for (int i = 0; i < data.ClipData.ItemCount; i++) uris.Add(data.ClipData.GetItemAt(i)!.Uri!);
        else if (data.Data != null) uris.Add(data.Data);
        if (uris.Count == 0) return;

        try
        {
            switch (requestCode)
            {
                case ReqProd: InputResolver.CopyTo(this, uris[0], ProdPath); break;
                case ReqTitle: InputResolver.CopyTo(this, uris[0], TitleKeysPath); break;
                case ReqBase: _base = uris[0]; _baseName = InputResolver.QueryName(this, uris[0]); break;
                case ReqUpdate: _update = uris[0]; _updateName = InputResolver.QueryName(this, uris[0]); break;
                case ReqDlc: foreach (var u in uris) _dlc.Add((u, InputResolver.QueryName(this, u))); break;
            }
        }
        catch (Exception ex)
        {
            Toast.MakeText(this, ex.Message, ToastLength.Long)!.Show();
        }
        RefreshStatus();
    }

    // ---------- Run ----------

    private void Log(string line) => RunOnUiThread(() =>
    {
        _logBuf.Append(line).Append('\n');
        if (_logBuf.Length > 40000) _logBuf.Remove(0, 15000);
        _log.Text = _logBuf.ToString();
        _logScroll.Post(() => _logScroll.FullScroll(FocusSearchDirection.Down));
    });

    private void Warn(string msg) => Toast.MakeText(this, msg, ToastLength.Long)!.Show();

    private void StartExtract()
    {
        if (_running) return;

        var inputs = new List<string>();
        if (_baseName != null) inputs.Add(_baseName);
        if (_updateName != null) inputs.Add(_updateName);
        inputs.AddRange(_dlc.Select(d => d.name));

        if (inputs.Count == 0) { Warn(L.T("errNoInput")); return; }
        bool hasProd = File.Exists(ProdPath);
        // .nup (Switch 2) packages are already decrypted, so they work without keys.
        if (!hasProd && !inputs.All(Extractor.IsNup)) { Warn(L.T("errProd")); return; }
        string outDir = _out.Text?.Trim() ?? "";
        if (outDir == "") { Warn(L.T("errOut")); return; }

        GetSharedPreferences(Prefs, FileCreationMode.Private)!.Edit()!.PutString("out", outDir)!.Apply();

        _running = true;
        _goBtn.Enabled = false;
        Window!.AddFlags(WindowManagerFlags.KeepScreenOn); // long extractions: don't let the screen/CPU sleep
        _logBuf.Clear();
        _log.Text = "";
        _bar.Progress = 0;

        var progress = new AndroidProgress(this, _bar);
        AUri baseUri = _base, updateUri = _update;
        var dlcUris = _dlc.Select(d => d.uri).ToList();
        bool exe = _cExe.Checked, rom = _cRom.Checked, nacp = _cNacp.Checked, dlc = _cDlc.Checked;
        string work = CacheDir!.AbsolutePath;
        string titleKeys = File.Exists(TitleKeysPath) ? TitleKeysPath : "";

        Task.Run(() =>
        {
            var picked = new List<PickedFile>();
            try
            {
                Directory.CreateDirectory(outDir);

                PickedFile Resolve(AUri u)
                {
                    var p = InputResolver.Resolve(this, u, work, Log);
                    picked.Add(p);
                    return p;
                }

                var o = new ExtractOptions
                {
                    ProdKeys = hasProd ? ProdPath : "", TitleKeys = titleKeys, OutputDir = outDir,
                    BaseFile = baseUri != null ? Resolve(baseUri).Path : "",
                    UpdateFile = updateUri != null ? Resolve(updateUri).Path : "",
                    ExeFs = exe, RomFs = rom, Nacp = nacp, DlcRomFs = dlc
                };
                foreach (var u in dlcUris) o.DlcFiles.Add(Resolve(u).Path);

                using (var ex = new Extractor(o, Log, progress))
                    ex.Run();

                Log(outDir);
                RunOnUiThread(() => { _bar.Progress = AndroidProgress.Max; Warn(L.T("logDone")); });
            }
            catch (Exception ex)
            {
                Log("ERROR: " + ex.Message);
                if (ex is UnauthorizedAccessException)
                    Log(S("Cannot write to that folder. Grant all-files access, or use the default app folder."));
                RunOnUiThread(() => Warn(ex.Message));
            }
            finally
            {
                foreach (var p in picked) p.Dispose();
                RunOnUiThread(() =>
                {
                    _running = false;
                    _goBtn.Enabled = true;
                    Window!.ClearFlags(WindowManagerFlags.KeepScreenOn);
                });
            }
        });
    }
}
