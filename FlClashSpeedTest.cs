using System;
using System.Collections.Generic;
using System.Data;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace FlClashSpeedTest
{
    internal static class Program
    {
        [STAThread]
        private static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            // 部分新机场/落地要求 TLS 1.2；.NET Framework 默认可能仍协商旧协议
            ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;

            if (args.Any(a => a == "--selftest"))
            {
                var info = MainForm.FindFlClashConfig();
                var text = info == null ? "no FlClash config found" :
                    "path=" + info.Path + "\ncontroller=" + info.Controller + "\nsecret=" + (string.IsNullOrEmpty(info.Secret) ? "(empty)" : "(set)") + "\nmixed=" + info.MixedPort;
                File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "selftest.log"), text, Encoding.UTF8);
                return;
            }

            var form = new MainForm();
            if (args.Any(a => a == "--filterbench"))
            {
                var kw = args.SkipWhile(a => a != "--filterbench").Skip(1).FirstOrDefault();
                if (string.IsNullOrEmpty(kw)) kw = "日本";
                form.Shown += async (s, e) =>
                {
                    form.LoadSettings();
                    await form.ConnectAsync();
                    form.SetFilterForTest(kw);
                    await Task.Delay(300);
                    string result;
                    try { result = await form.BenchAsync(); }
                    catch (Exception ex) { result = "FILTERBENCH ERROR: " + ex.Message; }
                    File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "filterbench.log"), "FILTER=" + kw + "\r\n" + result, Encoding.UTF8);
                    form.Close();
                };
            }
            else if (args.Any(a => a == "--filtertest"))
            {
                var kw = args.SkipWhile(a => a != "--filtertest").Skip(1).FirstOrDefault();
                if (string.IsNullOrEmpty(kw)) kw = "日本";
                form.Shown += async (s, e) =>
                {
                    form.LoadSettings();
                    await form.ConnectAsync();
                    await Task.Delay(300);
                    form.SetFilterForTest(kw);
                    await Task.Delay(300);
                    File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "filtertest.log"), form.Diagnostics(), Encoding.UTF8);
                    form.Close();
                };
            }
            else if (args.Any(a => a == "--benchtest"))
            {
                form.Shown += async (s, e) =>
                {
                    form.LoadSettings();
                    string result;
                    try { result = await form.BenchAsync(); }
                    catch (Exception ex) { result = "BENCH ERROR: " + ex.Message; }
                    File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "benchtest.log"), result, Encoding.UTF8);
                    form.Close();
                };
            }
            else if (args.Any(a => a == "--smoketest"))
            {
                form.Shown += async (s, e) =>
                {
                    form.LoadSettings();
                    await form.ConnectAsync();
                    await Task.Delay(500);
                    File.WriteAllText(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "smoketest.log"), form.Diagnostics(), Encoding.UTF8);
                    form.Close();
                };
            }
            else
            {
                form.Shown += async (s, e) => { form.LoadSettings(); await form.ConnectAsync(); };
            }
            Application.Run(form);
        }
    }

    public class ConfigInfo
    {
        public string Path;
        public string Controller;
        public string Secret;
        public int MixedPort;
    }

    internal class NodeSession
    {
        public string Node;
        public HttpClient Client;
        public HttpResponseMessage Response;
        public Stream Stream;
        public Stopwatch Timer;
        public double TtfbMs;
    }

    internal class TestResult
    {
        public string Node;
        public double SpeedMB;
        public double Mbps;
        public double TtfbMs;
        public long Bytes;
        public string Error;
    }

    public class MainForm : Form
    {
        private TextBox apiBox;
        private TextBox secretBox;
        private TextBox urlBox;
        private TextBox sizeBox;
        private ComboBox groupCombo;
        private NumericUpDown concurrencyBox;
        private Button btnConnect;
        private Button btnAll;
        private Button btnSel;
        private Button btnStop;
        private Button btnFast;
        private Button btnSwitch;
        private Button btnCloseConn;
        private DataGridView grid;
        private ProgressBar progress;
        private Label statusLabel;

        private readonly JavaScriptSerializer jss = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        private const string DefaultTestUrl = "https://proof.ovh.net/files/100Mb.dat";
        private const string OldDefaultTestUrl = "https://dl.google.com/chrome/mac/universal/stable/GGRO/googlechrome.dmg";
        private Dictionary<string, object> proxies;
        private string controller = "http://127.0.0.1:9090";
        private string secret = "";
        private string groupName = "";
        private string mixedPort = "7890";
        private string configPathFound = "";
        private readonly Dictionary<string, DataRow> rowByNode = new Dictionary<string, DataRow>();
        private readonly List<string> nodes = new List<string>();
        private readonly List<string> allNodes = new List<string>();
        private readonly List<string> savedFilters = new List<string>();
        private TextBox filterBox;
        private ComboBox filterPreset;
        private Button btnSaveFilter;
        private Button btnDelFilter;
        private Button btnClearFilter;
        private bool loadingPresets;
        private readonly string settingsPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "settings.json");
        private CancellationTokenSource cts;
        private bool testing;
        private bool loadingGroups;

        public MainForm()
        {
            Text = "FlClash 节点测速器";
            ClientSize = new Size(1140, 760);
            MinimumSize = new Size(1000, 620);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.FromArgb(246, 247, 249);
            Font = new Font("Microsoft YaHei UI", 9.5f);
            try { Icon = new Icon(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "app.ico")); } catch { }

            BuildUi();
            FormClosing += (s, e) =>
            {
                try { SaveSettings(); } catch { }
                try { if (cts != null) cts.Cancel(); } catch { }
            };
        }

        private void BuildUi()
        {
            var lblApi = new Label { Text = "API", Location = new Point(10, 16), AutoSize = true };
            Controls.Add(lblApi);
            apiBox = new TextBox { Location = new Point(45, 12), Size = new Size(210, 26) };
            Controls.Add(apiBox);

            var lblSecret = new Label { Text = "密钥", Location = new Point(265, 16), AutoSize = true };
            Controls.Add(lblSecret);
            secretBox = new TextBox { Location = new Point(302, 12), Size = new Size(150, 26), UseSystemPasswordChar = true };
            Controls.Add(secretBox);

            btnConnect = new Button { Text = "连接 / 刷新", Location = new Point(462, 10), Size = new Size(105, 29) };
            btnConnect.Click += async (s, e) => await ConnectAsync();
            Controls.Add(btnConnect);

            var lblGroup = new Label { Text = "测试组", Location = new Point(580, 16), AutoSize = true };
            Controls.Add(lblGroup);
            groupCombo = new ComboBox { Location = new Point(628, 12), Size = new Size(200, 26), DropDownStyle = ComboBoxStyle.DropDownList };
            groupCombo.SelectedIndexChanged += (s, e) =>
            {
                if (loadingGroups || groupCombo.SelectedItem == null) return;
                groupName = groupCombo.SelectedItem.ToString();
                RefreshNodes();
                SaveSettings();
            };
            Controls.Add(groupCombo);
            var lblGroupHint = new Label { Text = "仅手动组", Location = new Point(836, 16), AutoSize = true, ForeColor = Color.FromArgb(110, 110, 110) };
            Controls.Add(lblGroupHint);

            var lblUrl = new Label { Text = "测速 URL", Location = new Point(10, 56), AutoSize = true };
            Controls.Add(lblUrl);
            urlBox = new TextBox { Location = new Point(68, 52), Size = new Size(650, 26), Text = DefaultTestUrl };
            urlBox.Leave += (s, e) => SaveSettings();
            Controls.Add(urlBox);

            var lblSize = new Label { Text = "下载 MB", Location = new Point(730, 56), AutoSize = true };
            Controls.Add(lblSize);
            sizeBox = new TextBox { Location = new Point(792, 52), Size = new Size(42, 26), Text = "12" };
            sizeBox.Leave += (s, e) => SaveSettings();
            Controls.Add(sizeBox);

            var lblConc = new Label { Text = "并发", Location = new Point(845, 56), AutoSize = true };
            Controls.Add(lblConc);
            concurrencyBox = new NumericUpDown { Location = new Point(885, 52), Size = new Size(50, 26), Minimum = 1, Maximum = 10, Value = 3 };
            concurrencyBox.Leave += (s, e) => SaveSettings();
            Controls.Add(concurrencyBox);
            var lblConcHint = new Label { Text = "1-10（并发越高越快，但会互相抢带宽）", Location = new Point(940, 56), AutoSize = true, ForeColor = Color.FromArgb(110, 110, 110) };
            Controls.Add(lblConcHint);

            var lblFilter = new Label { Text = "筛选", Location = new Point(10, 92), AutoSize = true };
            Controls.Add(lblFilter);
            filterBox = new TextBox { Location = new Point(48, 88), Size = new Size(180, 26) };
            filterBox.TextChanged += (s, e) => { if (!loadingPresets && proxies != null) ApplyFilter(); };
            Controls.Add(filterBox);
            btnSaveFilter = new Button { Text = "保存当前", Location = new Point(236, 86), Size = new Size(78, 28) };
            btnSaveFilter.Click += (s, e) => SaveCurrentFilter();
            Controls.Add(btnSaveFilter);
            var lblPreset = new Label { Text = "已存", Location = new Point(322, 92), AutoSize = true };
            Controls.Add(lblPreset);
            filterPreset = new ComboBox { Location = new Point(356, 88), Size = new Size(160, 26), DropDownStyle = ComboBoxStyle.DropDownList };
            filterPreset.SelectedIndexChanged += (s, e) =>
            {
                if (loadingPresets || filterPreset.SelectedItem == null) return;
                var k = filterPreset.SelectedItem.ToString();
                filterBox.Text = k;
                ApplyFilter();
                btnDelFilter.Enabled = true;
            };
            Controls.Add(filterPreset);
            btnDelFilter = new Button { Text = "删除", Location = new Point(524, 86), Size = new Size(58, 28), Enabled = false };
            btnDelFilter.Click += (s, e) => DeleteSelectedFilter();
            Controls.Add(btnDelFilter);
            btnClearFilter = new Button { Text = "清空", Location = new Point(588, 86), Size = new Size(58, 28) };
            btnClearFilter.Click += (s, e) => { filterBox.Text = ""; ApplyFilter(); };
            Controls.Add(btnClearFilter);
            var lblFilterHint = new Label { Text = "输入关键词即时过滤；可保存常用词到下拉列表", Location = new Point(656, 92), AutoSize = true, ForeColor = Color.FromArgb(110, 110, 110) };
            Controls.Add(lblFilterHint);

            btnAll = new Button { Text = "测试全部", Location = new Point(10, 126), Size = new Size(90, 30) };
            btnSel = new Button { Text = "测试所选", Location = new Point(108, 126), Size = new Size(90, 30) };
            btnStop = new Button { Text = "停止", Location = new Point(206, 126), Size = new Size(65, 30), Enabled = false };
            btnFast = new Button { Text = "测全部并切最快", Location = new Point(280, 126), Size = new Size(135, 30) };
            btnSwitch = new Button { Text = "切换到所选", Location = new Point(424, 126), Size = new Size(105, 30) };
            btnCloseConn = new Button { Text = "断开旧连接", Location = new Point(812, 126), Size = new Size(105, 30) };
            Controls.AddRange(new Control[] { btnAll, btnSel, btnStop, btnFast, btnSwitch, btnCloseConn });

            progress = new ProgressBar { Location = new Point(548, 130), Size = new Size(250, 22) };
            Controls.Add(progress);

            grid = new DataGridView
            {
                Location = new Point(10, 166),
                Size = new Size(1120, 520),
                Anchor = AnchorStyles.Top | AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom,
                AllowUserToAddRows = false,
                AllowUserToDeleteRows = false,
                ReadOnly = true,
                RowHeadersVisible = false,
                SelectionMode = DataGridViewSelectionMode.FullRowSelect,
                MultiSelect = true,
                AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
                BackgroundColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle
            };
            Controls.Add(grid);

            statusLabel = new Label
            {
                Location = new Point(10, 700),
                Size = new Size(1120, 46),
                Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom,
                ForeColor = Color.FromArgb(70, 70, 70)
            };
            Controls.Add(statusLabel);

            btnAll.Click += async (s, e) => await TestAsync(nodes.ToList(), false);
            btnSel.Click += async (s, e) =>
            {
                var selected = SelectedNodes();
                if (selected.Count == 0) { SetStatus("请先在表格里选中节点（可按住 Ctrl 多选）。"); return; }
                await TestAsync(selected, false);
            };
            btnStop.Click += (s, e) => { if (cts != null) cts.Cancel(); SetStatus("正在停止，当前测速会尽快结束并恢复原节点…"); };
            btnFast.Click += async (s, e) => await TestAsync(nodes.ToList(), true);
            btnSwitch.Click += async (s, e) => await SwitchSelectedAsync();
            btnCloseConn.Click += async (s, e) =>
            {
                try
                {
                    await ApiRawAsync(HttpMethod.Delete, "/connections", null);
                    SetStatus("已断开所有旧连接；新连接会使用当前选中的节点。");
                }
                catch (Exception ex)
                {
                    SetStatus("断开旧连接失败：" + ex.Message);
                }
            };
            grid.CellDoubleClick += async (s, e) =>
            {
                if (e.RowIndex < 0 || testing) return;
                var name = Convert.ToString(grid.Rows[e.RowIndex].Cells["Node"].Value);
                if (!string.IsNullOrEmpty(name)) await SwitchToNodeAsync(name);
            };
        }

        public static ConfigInfo FindFlClashConfig()
        {
            var appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            var userProfile = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
            var candidates = new List<string>
            {
                Path.Combine(appData, "FlClash", "config.yaml"),
                Path.Combine(appData, "com.follow.clash", "config.yaml"),
                Path.Combine(appData, "com.follow", "clash", "config.yaml"),
                Path.Combine(localAppData, "FlClash", "config.yaml"),
                Path.Combine(userProfile, ".config", "FlClash", "config.yaml")
            };
            foreach (var p in candidates)
            {
                if (!File.Exists(p)) continue;
                try
                {
                    var text = File.ReadAllText(p, Encoding.UTF8);
                    var mc = Regex.Match(text, @"(?m)^\s*external-controller:\s*[""']?([^""'#\r\n]+)");
                    var ms = Regex.Match(text, @"(?m)^\s*secret:\s*[""']?([^""'#\r\n]+)");
                    var mm = Regex.Match(text, @"(?m)^\s*mixed-port:\s*(\d+)");
                    var ctrl = mc.Success ? mc.Groups[1].Value.Trim() : "";
                    if (string.IsNullOrEmpty(ctrl)) ctrl = "127.0.0.1:9090";
                    ctrl = Regex.Replace(ctrl, @"^(0\.0\.0\.0|\[::\]):", "127.0.0.1:");
                    if (!ctrl.StartsWith("http")) ctrl = "http://" + ctrl;
                    return new ConfigInfo
                    {
                        Path = p,
                        Controller = ctrl,
                        Secret = ms.Success ? ms.Groups[1].Value.Trim() : "",
                        MixedPort = mm.Success ? int.Parse(mm.Groups[1].Value) : 0
                    };
                }
                catch { }
            }
            return null;
        }

        public void LoadSettings()
        {
            if (File.Exists(settingsPath))
            {
                try
                {
                    var d = jss.Deserialize<Dictionary<string, object>>(File.ReadAllText(settingsPath, Encoding.UTF8));
                    if (d == null) d = new Dictionary<string, object>();
                    apiBox.Text = GetString(d, "Controller", apiBox.Text);
                    secretBox.Text = GetString(d, "Secret", "");
                    groupName = GetString(d, "Group", groupName);
                    var savedUrl = GetString(d, "TestUrl", "");
                    urlBox.Text = (string.IsNullOrEmpty(savedUrl) || savedUrl == OldDefaultTestUrl) ? DefaultTestUrl : savedUrl;
                    sizeBox.Text = GetString(d, "DownloadMB", sizeBox.Text);
                    mixedPort = GetString(d, "MixedPort", mixedPort);
                    int conc;
                    if (int.TryParse(GetString(d, "Concurrency", ""), out conc) && conc >= 1 && conc <= 10) concurrencyBox.Value = conc;
                    object fv;
                    savedFilters.Clear();
                    if (d.TryGetValue("Filters", out fv))
                    {
                        foreach (var f in AsStringList(fv))
                        {
                            var t = f.Trim();
                            if (t.Length > 0 && !savedFilters.Any(x => x.Equals(t, StringComparison.OrdinalIgnoreCase))) savedFilters.Add(t);
                        }
                    }
                }
                catch { }
            }
            var conf = FindFlClashConfig();
            if (conf != null)
            {
                configPathFound = conf.Path;
                apiBox.Text = conf.Controller;
                secretBox.Text = conf.Secret;
                if (conf.MixedPort > 0) mixedPort = conf.MixedPort.ToString();
            }
            if (string.IsNullOrEmpty(apiBox.Text)) apiBox.Text = controller;
            PopulatePresetCombo();
        }

        private void SaveSettings()
        {
            try
            {
                var d = new Dictionary<string, object>
                {
                    { "Controller", apiBox.Text.Trim() },
                    { "Secret", secretBox.Text },
                    { "Group", groupCombo.SelectedItem == null ? "" : groupCombo.SelectedItem.ToString() },
                    { "TestUrl", urlBox.Text.Trim() },
                    { "DownloadMB", sizeBox.Text.Trim() },
                    { "Concurrency", ((int)concurrencyBox.Value).ToString() },
                    { "Filters", savedFilters },
                    { "MixedPort", mixedPort }
                };
                File.WriteAllText(settingsPath, jss.Serialize(d), Encoding.UTF8);
            }
            catch { }
        }

        public void SetFilterForTest(string keyword)
        {
            filterBox.Text = keyword;
            ApplyFilter();
        }

        public string Diagnostics()
        {
            return "STATUS=" + statusLabel.Text + "\r\nGROUPS=" + string.Join(" | ", groupCombo.Items.Cast<object>().Select(x => x.ToString()).ToArray()) + "\r\nNODES=" + string.Join(" | ", nodes.ToArray()) + "\r\nFILTER=" + (filterBox == null ? "" : filterBox.Text) + "\r\nSAVED=" + string.Join(" | ", savedFilters.ToArray()) + "\r\nCONFIG=" + configPathFound;
        }

        private static string GetString(Dictionary<string, object> d, string key, string fallback)
        {
            object v;
            if (d != null && d.TryGetValue(key, out v) && v != null) return Convert.ToString(v);
            return fallback;
        }

        private static Dictionary<string, object> AsDict(object o) { return o as Dictionary<string, object>; }

        private static List<string> AsStringList(object o)
        {
            var result = new List<string>();
            var arr = o as object[];
            if (arr != null) { foreach (var x in arr) if (x != null) result.Add(Convert.ToString(x)); return result; }
            var arr2 = o as System.Collections.ArrayList;
            if (arr2 != null) { foreach (var x in arr2) if (x != null) result.Add(Convert.ToString(x)); }
            return result;
        }

        private async Task<string> ApiRawAsync(HttpMethod method, string path, string body)
        {
            var baseUrl = controller.TrimEnd('/');
            using (var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) })
            using (var req = new HttpRequestMessage(method, baseUrl + path))
            {
                if (!string.IsNullOrEmpty(secret))
                    req.Headers.Authorization = new System.Net.Http.Headers.AuthenticationHeaderValue("Bearer", secret);
                if (!string.IsNullOrEmpty(body))
                    req.Content = new StringContent(body, Encoding.UTF8, "application/json");
                using (var resp = await client.SendAsync(req))
                {
                    var text = await resp.Content.ReadAsStringAsync();
                    if (!resp.IsSuccessStatusCode) throw new Exception("HTTP " + (int)resp.StatusCode + " " + text);
                    return text;
                }
            }
        }

        private async Task<Dictionary<string, object>> ApiJsonAsync(HttpMethod method, string path, string body)
        {
            var text = await ApiRawAsync(method, path, body);
            if (string.IsNullOrEmpty(text)) return null;
            return jss.Deserialize<Dictionary<string, object>>(text);
        }

        public async Task ConnectAsync()
        {
            if (testing) return;
            try
            {
                controller = apiBox.Text.Trim();
                if (string.IsNullOrEmpty(controller)) controller = "http://127.0.0.1:9090";
                if (!controller.StartsWith("http")) controller = "http://" + controller;
                secret = secretBox.Text;
                var cfg = await ApiJsonAsync(HttpMethod.Get, "/configs", null);
                if (cfg != null)
                {
                    object mp;
                    if (cfg.TryGetValue("mixed-port", out mp) && mp != null) mixedPort = Convert.ToString(mp);
                    else if (cfg.TryGetValue("port", out mp) && mp != null) mixedPort = Convert.ToString(mp);
                }
                var root = await ApiJsonAsync(HttpMethod.Get, "/proxies", null);
                proxies = root != null && root.ContainsKey("proxies") ? AsDict(root["proxies"]) : null;
                if (proxies == null) throw new Exception("API 没有返回 proxies");
                var groups = new List<string>();
                foreach (var kv in proxies)
                {
                    var d = AsDict(kv.Value);
                    if (d != null && d.ContainsKey("type") && Convert.ToString(d["type"]) == "Selector") groups.Add(kv.Key);
                }
                groups.Sort();
                loadingGroups = true;
                groupCombo.Items.Clear();
                foreach (var g in groups) groupCombo.Items.Add(g);
                if (groupCombo.Items.Count == 0)
                {
                    loadingGroups = false;
                    SetStatus("已连接，但当前没有 Selector 策略组。请先建一个 select 组（例如 节点选择）。");
                    return;
                }
                groupName = PickDefaultGroup(groups);
                groupCombo.SelectedItem = groupName;
                loadingGroups = false;
                RefreshNodes();
                SaveSettings();
            }
            catch (Exception ex)
            {
                loadingGroups = false;
                SetStatus("连接失败：" + ex.Message + " —— 请确认 FlClash 已启动，且 设置 → 外部控制器 已开启。");
            }
        }

        private bool IsInfoNode(string name)
        {
            return Regex.IsMatch(name, "剩余流量|距离下次重置|套餐到期|官网|到期时间|过期时间");
        }

        private bool IsGroupProxy(string name)
        {
            var d = GetProxy(name);
            if (d == null || !d.ContainsKey("type")) return false;
            var t = Convert.ToString(d["type"]);
            return t == "Selector" || t == "URLTest" || t == "Fallback" || t == "LoadBalance" || t == "Relay" || t == "Pass";
        }

        private bool IsLeafProxy(string name)
        {
            var d = GetProxy(name);
            if (d == null || !d.ContainsKey("type")) return false;
            var t = Convert.ToString(d["type"]);
            return t != "Selector" && t != "URLTest" && t != "Fallback" && t != "LoadBalance" && t != "Relay" && t != "Pass" && t != "Direct" && t != "Reject" && t != "Compatible";
        }

        private Dictionary<string, object> GetProxy(string name)
        {
            if (proxies == null) return null;
            object v;
            if (proxies.TryGetValue(name, out v)) return AsDict(v);
            return null;
        }

        private Dictionary<string, object> GetGroupInfo()
        {
            return GetProxy(groupName);
        }

        private string PickDefaultGroup(List<string> groups)
        {
            // 保留用户手动选过的非 GLOBAL 组；换机场后旧组名不存在时自动找主出口组
            if (!string.IsNullOrEmpty(groupName) && groups.Contains(groupName) &&
                !string.Equals(groupName, "GLOBAL", StringComparison.OrdinalIgnoreCase))
                return groupName;
            var candidates = groups.Where(g => !string.Equals(g, "GLOBAL", StringComparison.OrdinalIgnoreCase)).ToList();
            if (candidates.Count == 0) return groups[0];
            var chosen = candidates.FirstOrDefault(g => g.Contains("节点选择"));
            if (chosen == null) chosen = candidates.FirstOrDefault(g => g.Equals("Proxy", StringComparison.OrdinalIgnoreCase) || g.Contains("代理") || g.Contains("节点"));
            if (chosen == null)
            {
                chosen = candidates.OrderByDescending(g =>
                {
                    var d = GetProxy(g);
                    return (d != null && d.ContainsKey("all")) ? AsStringList(d["all"]).Count : 0;
                }).FirstOrDefault();
            }
            return chosen ?? candidates[0];
        }

        private void RefreshNodes()
        {
            allNodes.Clear();
            var g = GetGroupInfo();
            if (g == null || !g.ContainsKey("all")) { SetStatus("策略组不存在或没有节点。"); return; }
            var all = AsStringList(g["all"]);
            foreach (var n in all)
            {
                if (IsInfoNode(n)) continue;
                var d = GetProxy(n);
                if (d != null && d.ContainsKey("type"))
                {
                    var t = Convert.ToString(d["type"]);
                    if (t == "Direct" || t == "Reject" || t == "Compatible") continue;
                }
                allNodes.Add(n);
            }
            if (allNodes.Count == 0) allNodes.AddRange(all);
            ApplyFilter();
        }

        private void ApplyFilter()
        {
            if (proxies == null || filterBox == null) return;
            var g = GetGroupInfo();
            if (g == null) return;
            var keyword = filterBox.Text == null ? "" : filterBox.Text.Trim();
            var matched = keyword.Length == 0
                ? allNodes.ToList()
                : allNodes.Where(n => n.IndexOf(keyword, StringComparison.OrdinalIgnoreCase) >= 0).ToList();

            rowByNode.Clear();
            nodes.Clear();
            nodes.AddRange(matched);

            var now = g.ContainsKey("now") ? Convert.ToString(g["now"]) : "";
            var table = new DataTable();
            foreach (var c in new[] { "Node", "Speed", "Mbps", "Latency", "Status", "Current" }) table.Columns.Add(c);
            foreach (var n in nodes)
            {
                var r = table.NewRow();
                r["Node"] = n;
                r["Speed"] = "—";
                r["Mbps"] = "—";
                r["Latency"] = "—";
                r["Status"] = IsGroupProxy(n) ? "自动组（不测，可切换）" : "未测";
                r["Current"] = (n == now) ? "●" : "";
                table.Rows.Add(r);
                rowByNode[n] = r;
            }
            grid.DataSource = table;
            grid.Columns["Node"].HeaderText = "节点";
            grid.Columns["Speed"].HeaderText = "MB/s";
            grid.Columns["Mbps"].HeaderText = "Mbps";
            grid.Columns["Latency"].HeaderText = "首字节 ms";
            grid.Columns["Status"].HeaderText = "状态";
            grid.Columns["Current"].HeaderText = "当前";
            grid.Columns["Current"].FillWeight = 35;
            grid.Columns["Speed"].FillWeight = 55;
            grid.Columns["Mbps"].FillWeight = 55;
            grid.Columns["Latency"].FillWeight = 70;
            grid.Columns["Status"].FillWeight = 110;
            var leafCount = nodes.Count(IsLeafProxy);
            var allLeafCount = allNodes.Count(IsLeafProxy);
            progress.Maximum = Math.Max(1, leafCount);
            progress.Value = 0;
            var msg = "已读取分组 [" + groupName + "]，共 " + allNodes.Count + " 项（" + allLeafCount + " 个叶子节点）";
            if (keyword.Length > 0) msg += "，筛选「" + keyword + "」后显示 " + nodes.Count + " 项（" + leafCount + " 个叶子节点）";
            msg += "，当前 [" + now + "]，代理端口 " + mixedPort;
            if (keyword.Length > 0 && nodes.Count == 0) msg = "没有匹配「" + keyword + "」的节点；可清空筛选或换关键词。当前 [" + now + "]，代理端口 " + mixedPort;
            SetStatus(msg);
        }

        private void PopulatePresetCombo()
        {
            if (filterPreset == null) return;
            loadingPresets = true;
            filterPreset.Items.Clear();
            foreach (var f in savedFilters) filterPreset.Items.Add(f);
            filterPreset.SelectedIndex = -1;
            loadingPresets = false;
            filterPreset.Enabled = savedFilters.Count > 0;
            btnDelFilter.Enabled = false;
        }

        private void SaveCurrentFilter()
        {
            var keyword = filterBox.Text == null ? "" : filterBox.Text.Trim();
            if (keyword.Length == 0) { SetStatus("筛选框是空的，先输入关键词再保存。"); return; }
            if (!savedFilters.Any(x => x.Equals(keyword, StringComparison.OrdinalIgnoreCase)))
            {
                savedFilters.Add(keyword);
                SaveSettings();
                SetStatus("已保存关键词「" + keyword + "」，可在下拉列表里选择。");
            }
            else
            {
                SetStatus("关键词「" + keyword + "」已经在列表里了。");
            }
            PopulatePresetCombo();
            var idx = savedFilters.FindIndex(x => x.Equals(keyword, StringComparison.OrdinalIgnoreCase));
            if (idx >= 0)
            {
                loadingPresets = true;
                filterPreset.SelectedIndex = idx;
                loadingPresets = false;
                btnDelFilter.Enabled = true;
            }
        }

        private void DeleteSelectedFilter()
        {
            if (filterPreset.SelectedItem == null) { SetStatus("请先在下拉列表里选择一个已保存关键词。"); return; }
            var keyword = filterPreset.SelectedItem.ToString();
            savedFilters.RemoveAll(x => x.Equals(keyword, StringComparison.OrdinalIgnoreCase));
            SaveSettings();
            PopulatePresetCombo();
            if (filterBox.Text.Trim().Equals(keyword, StringComparison.OrdinalIgnoreCase)) filterBox.Text = "";
            ApplyFilter();
            SetStatus("已删除保存的关键词「" + keyword + "」。");
        }

        private async Task<string> CurrentNodeAsync()
        {
            try
            {
                var d = await ApiJsonAsync(HttpMethod.Get, "/proxies/" + Uri.EscapeDataString(groupName), null);
                if (d != null && d.ContainsKey("now")) return Convert.ToString(d["now"]);
            }
            catch { }
            return null;
        }

        private async Task SetNodeAsync(string node)
        {
            if (string.IsNullOrEmpty(node)) return;
            var body = jss.Serialize(new Dictionary<string, object> { { "name", node } });
            await ApiRawAsync(HttpMethod.Put, "/proxies/" + Uri.EscapeDataString(groupName), body);
            await Task.Delay(160);
        }

        private async Task UpdateCurrentRowsAsync()
        {
            var now = await CurrentNodeAsync();
            if (now == null) return;
            foreach (var kv in rowByNode) kv.Value["Current"] = (kv.Key == now) ? "●" : "";
            grid.Refresh();
        }

        private List<string> SelectedNodes()
        {
            var result = new List<string>();
            foreach (DataGridViewRow r in grid.SelectedRows)
            {
                var v = Convert.ToString(r.Cells["Node"].Value);
                if (!string.IsNullOrEmpty(v)) result.Add(v);
            }
            return result;
        }

        private void UpdateRow(string node, string status, string speed, string mbps, string ttfb)
        {
            DataRow r;
            if (!rowByNode.TryGetValue(node, out r)) return;
            r["Status"] = status;
            r["Speed"] = speed;
            r["Mbps"] = mbps;
            r["Latency"] = ttfb;
            grid.Refresh();
        }

        private void SetTestingUi(bool on)
        {
            testing = on;
            btnAll.Enabled = !on;
            btnSel.Enabled = !on;
            btnFast.Enabled = !on;
            btnSwitch.Enabled = !on;
            btnCloseConn.Enabled = !on;
            btnConnect.Enabled = !on;
            btnStop.Enabled = on;
            groupCombo.Enabled = !on;
            concurrencyBox.Enabled = !on;
            filterBox.Enabled = !on;
            btnSaveFilter.Enabled = !on;
            btnClearFilter.Enabled = !on;
            filterPreset.Enabled = !on && savedFilters.Count > 0;
            btnDelFilter.Enabled = !on && filterPreset.SelectedItem != null;
        }

        private async Task<NodeSession> OpenSessionAsync(string node, string url, CancellationToken token)
        {
            var handler = new HttpClientHandler();
            handler.Proxy = new WebProxy("http://127.0.0.1:" + mixedPort);
            handler.UseProxy = true;
            var client = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(25) };
            var req = new HttpRequestMessage(HttpMethod.Get, url);
            req.Headers.ConnectionClose = true;
            var sw = Stopwatch.StartNew();
            try
            {
                var resp = await client.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
                var ttfb = sw.Elapsed.TotalMilliseconds;
                if (!resp.IsSuccessStatusCode) throw new Exception("HTTP " + (int)resp.StatusCode);
                var stream = await resp.Content.ReadAsStreamAsync().ConfigureAwait(false);
                return new NodeSession { Node = node, Client = client, Response = resp, Stream = stream, Timer = sw, TtfbMs = ttfb };
            }
            catch
            {
                try { client.Dispose(); } catch { }
                throw;
            }
        }

        private async Task<TestResult> ReadSessionAsync(NodeSession s, int sizeMB, CancellationToken token)
        {
            var result = new TestResult { Node = s.Node, TtfbMs = s.TtfbMs };
            try
            {
                var buf = new byte[65536];
                long total = 0;
                long limit = (long)sizeMB * 1024L * 1024L;
                var sw = new Stopwatch();
                sw.Start();
                while (total < limit)
                {
                    int n = await s.Stream.ReadAsync(buf, 0, buf.Length, token).ConfigureAwait(false);
                    if (n <= 0) break;
                    total += n;
                    if (sw.Elapsed.TotalSeconds > 25) break;
                }
                sw.Stop();
                result.Bytes = total;
                if (total < 262144) throw new Exception("下载数据太少（" + total + " 字节）");
                var sec = Math.Max(0.001, sw.Elapsed.TotalSeconds);
                result.SpeedMB = Math.Round((total / 1048576.0) / sec, 2);
                result.Mbps = Math.Round(result.SpeedMB * 8, 1);
            }
            catch (Exception ex)
            {
                result.Error = ex is OperationCanceledException ? "已取消" : ex.Message;
            }
            finally
            {
                try { if (s.Stream != null) s.Stream.Dispose(); } catch { }
                try { if (s.Response != null) s.Response.Dispose(); } catch { }
                try { if (s.Client != null) s.Client.Dispose(); } catch { }
            }
            return result;
        }

        private async Task TestAsync(List<string> names, bool autoSwitch)
        {
            if (testing) return;
            if (string.IsNullOrEmpty(groupName)) { SetStatus("请先连接 FlClash 并选择测试组。"); return; }
            var leaves = names.Where(IsLeafProxy).ToList();
            if (leaves.Count == 0) { SetStatus("所选项目都是自动组（如 自动选择），没有可测的叶子节点。"); return; }
            var url = urlBox.Text.Trim();
            if (string.IsNullOrEmpty(url)) { SetStatus("请填写测速 URL。"); return; }
            int size;
            if (!int.TryParse(sizeBox.Text.Trim(), out size) || size < 1) { SetStatus("下载大小要填正整数（MB）。"); return; }
            int conc = (int)concurrencyBox.Value;
            if (conc < 1) conc = 1;
            if (conc > 10) conc = 10;

            var prev = await CurrentNodeAsync();
            cts = new CancellationTokenSource();
            var token = cts.Token;
            SetTestingUi(true);
            var best = new TestResult();
            progress.Maximum = Math.Max(1, leaves.Count);
            progress.Value = 0;
            int completed = 0;
            bool canceled = false;
            string errorMessage = null;
            try
            {
                for (int start = 0; start < leaves.Count; start += conc)
                {
                    if (token.IsCancellationRequested) break;
                    var batch = leaves.Skip(start).Take(conc).ToList();
                    var sessions = new List<NodeSession>();
                    foreach (var node in batch)
                    {
                        if (token.IsCancellationRequested) break;
                        UpdateRow(node, "切换节点…", "…", "…", "…");
                        SetStatus("正在连接：" + node + "（并发 " + conc + "）");
                        try
                        {
                            await SetNodeAsync(node);
                            UpdateRow(node, "连接中…", "…", "…", "…");
                            var s = await OpenSessionAsync(node, url, token);
                            sessions.Add(s);
                        }
                        catch (Exception ex)
                        {
                            UpdateRow(node, "失败：" + ShortError(ex), "—", "—", "—");
                        }
                    }
                    try { await SetNodeAsync(prev); } catch { }
                    if (sessions.Count > 0)
                    {
                        var tasks = sessions.Select(s => ReadSessionAsync(s, size, token)).ToArray();
                        var results = await Task.WhenAll(tasks);
                        foreach (var r in results)
                        {
                            if (!string.IsNullOrEmpty(r.Error))
                            {
                                UpdateRow(r.Node, "失败：" + r.Error, "—", "—", "—");
                            }
                            else
                            {
                                UpdateRow(r.Node, "完成", r.SpeedMB.ToString("0.00"), r.Mbps.ToString("0.0"), r.TtfbMs.ToString("0"));
                                if (best.Node == null || r.SpeedMB > best.SpeedMB) best = r;
                            }
                        }
                    }
                    completed += batch.Count;
                    progress.Value = Math.Min(completed, progress.Maximum);
                    SetStatus("已完成 " + completed + "/" + leaves.Count + "（并发 " + conc + "）");
                }
            }
            catch (OperationCanceledException)
            {
                canceled = true;
            }
            catch (Exception ex)
            {
                errorMessage = ex.Message;
            }
            finally
            {
                try { if (cts != null) cts.Dispose(); } catch { }
                cts = null;
                SetTestingUi(false);
            }

            if (token.IsCancellationRequested) canceled = true;
            if (canceled)
            {
                await RestoreNodeAsync(prev);
                SetStatus("已停止，已恢复原节点。");
            }
            else if (errorMessage != null)
            {
                await RestoreNodeAsync(prev);
                SetStatus("测速出错：" + errorMessage);
            }
            else if (autoSwitch && best.Node != null)
            {
                try
                {
                    await SetNodeAsync(best.Node);
                    await UpdateCurrentRowsAsync();
                    SetStatus("已自动切换到最快节点：" + best.Node + "（" + best.SpeedMB.ToString("0.00") + " MB/s）");
                }
                catch (Exception ex)
                {
                    SetStatus("已测速，但切换失败：" + ex.Message);
                }
            }
            else
            {
                await RestoreNodeAsync(prev);
                SetStatus("测速完成。双击行可手动切换节点。");
            }
            SaveSettings();
        }

        private async Task RestoreNodeAsync(string prev)
        {
            try
            {
                if (!string.IsNullOrEmpty(prev)) await SetNodeAsync(prev);
                await UpdateCurrentRowsAsync();
            }
            catch { }
        }

        private static string ShortError(Exception ex)
        {
            var m = ex.Message;
            var inner = ex.InnerException;
            while (inner != null)
            {
                m += " / " + inner.Message;
                inner = inner.InnerException;
            }
            if (m.Length > 140) m = m.Substring(0, 140) + "…";
            return m;
        }

        public async Task<string> BenchAsync()
        {
            if (proxies == null) await ConnectAsync();
            var leaves = nodes.Where(IsLeafProxy).Take(2).ToList();
            if (leaves.Count == 0) return "no leaf nodes";
            concurrencyBox.Value = Math.Min(2, leaves.Count);
            sizeBox.Text = "2";
            await TestAsync(leaves, false);
            var sb = new StringBuilder();
            sb.AppendLine("TESTED=" + string.Join(" | ", leaves.ToArray()));
            foreach (var n in leaves)
            {
                DataRow r;
                if (rowByNode.TryGetValue(n, out r))
                    sb.AppendLine(n + " | " + Convert.ToString(r["Status"]) + " | " + Convert.ToString(r["Speed"]) + " MB/s | " + Convert.ToString(r["Latency"]) + " ms");
            }
            sb.AppendLine("CURRENT=" + (await CurrentNodeAsync()));
            return sb.ToString();
        }

        private async Task SwitchToNodeAsync(string name)
        {
            if (testing) { SetStatus("测速中，先停止再切换。"); return; }
            try
            {
                await SetNodeAsync(name);
                await UpdateCurrentRowsAsync();
                SaveSettings();
                SetStatus("已切换到：" + name);
            }
            catch (Exception ex)
            {
                SetStatus("切换失败：" + ex.Message);
            }
        }

        private async Task SwitchSelectedAsync()
        {
            var selected = SelectedNodes();
            if (selected.Count == 0) { SetStatus("请先选中一个节点。"); return; }
            await SwitchToNodeAsync(selected[0]);
        }

        private void SetStatus(string text)
        {
            statusLabel.Text = text;
        }
    }
}
