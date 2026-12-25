// msedgewebview2 と本体の CPU 時間を細かく測る(PowerShell 5.1 の Add-Type 用なので C# 5 の書き方)。
using System; using System.Collections.Generic; using System.Diagnostics; using System.Linq; using System.Management; using System.Threading;
public class Sampler {
  class P { public string Kind = "?"; public double Last, Total; }
  readonly Dictionary<int, P> procs = new Dictionary<int, P>();
  readonly List<double[]> samples = new List<double[]>();
  readonly Stopwatch clock = new Stopwatch();
  volatile bool stop; Thread thread;
  void Take(bool first) {
    double sum = 0;
    foreach (var name in new[] { "msedgewebview2", "ClaudeUsageMeter" }) foreach (var q in Process.GetProcessesByName(name)) {
      try {
        double cpu = q.TotalProcessorTime.TotalSeconds; P p;
        if (!procs.TryGetValue(q.Id, out p)) { p = new P { Last = first ? cpu : 0, Kind = name == "ClaudeUsageMeter" ? "app" : "?" }; procs[q.Id] = p; if (p.Kind == "?") { int id = q.Id; ThreadPool.QueueUserWorkItem(_ => Name(id, p)); } }
        double d = Math.Max(0, cpu - p.Last); p.Last = cpu; p.Total += d; sum += d;
      } catch { } finally { q.Dispose(); }
    }
    samples.Add(new[] { clock.Elapsed.TotalSeconds, sum });
  }
  static void Name(int id, P p) {
    try { foreach (var o in new ManagementObjectSearcher("SELECT CommandLine FROM Win32_Process WHERE ProcessId=" + id).Get()) {
      var m = System.Text.RegularExpressions.Regex.Match("" + o["CommandLine"], @"--type=(\S+)(.*--utility-sub-type=(\w+))?");
      p.Kind = m.Success ? m.Groups[1].Value + (m.Groups[3].Success ? ":" + m.Groups[3].Value : "") : "browser"; } } catch { }
  }
  public void Start() { clock.Start(); Take(true); thread = new Thread(() => { while (!stop) { Thread.Sleep(100); Take(false); } }); thread.IsBackground = true; thread.Start(); }
  public string Stop() {
    stop = true; thread.Join(); Thread.Sleep(300);
    double total = samples.Skip(1).Sum(s => s[1]), peak = 0;
    for (int i = 1; i < samples.Count; i++) { double sum = 0, t0 = samples[i - 1][0]; int j = i; for (; j < samples.Count && samples[j][0] - t0 <= 1.05; j++) sum += samples[j][1]; if (j < samples.Count) peak = Math.Max(peak, sum / (samples[j - 1][0] - t0)); }
    var line = new List<string>(); double acc = 0, next = 1;
    foreach (var s in samples.Skip(1)) { acc += s[1]; if (s[0] >= next) { line.Add(acc.ToString("0.00")); acc = 0; next += 1; } }
    return string.Format("total {0:0.00} cpu-s, peak 1s {1:0.00} cores | per second: {2} | {3}", total, peak, string.Join(" ", line),
      string.Join(", ", procs.Values.GroupBy(p => p.Kind).Select(g => new { g.Key, T = g.Sum(p => p.Total) }).Where(g => g.T > 0.03).OrderByDescending(g => g.T).Select(g => g.Key + " " + g.T.ToString("0.00"))));
  }
}
