using Microsoft.AspNetCore.Mvc;
using System;
using System.IO;
using System.Text;

namespace Logcat;

// Log sink cho app: trang SISI (WebView) gui console.log + su kien <video> ve day,
// luu ra logs/app-YYYY-MM-DD.log de agent doc truc tiep (khong can user chup man hinh).
//
//   GET /logcat?s=<text>      -> append 1 dong
//   GET /logcat?lines=200     -> tra N dong cuoi (text/plain)
//   GET /logcat?clear=1       -> xoa file hom nay
// Dung GET vi POST bi middleware cua Lampac doc body -> 500.
[ApiController]
public class LogcatController : ControllerBase
{
    static readonly object _lock = new();

    static string Dir => Path.Combine(AppContext.BaseDirectory, "logs");
    static string FilePath => Path.Combine(Dir, "app-" + DateTime.Now.ToString("yyyy-MM-dd") + ".log");

    [HttpGet, Route("logcat")]
    public IActionResult Get(string s, int lines = 200, int clear = 0)
    {
        if (!string.IsNullOrEmpty(s))
        {
            if (s.Length > 2000)
                s = s.Substring(0, 2000);

            Directory.CreateDirectory(Dir);
            lock (_lock)
                System.IO.File.AppendAllText(FilePath, DateTime.Now.ToString("HH:mm:ss.fff") + " " + s + "\n");

            return Content("ok");
        }

        if (!System.IO.File.Exists(FilePath))
            return Content("(empty)");

        if (clear == 1)
        {
            System.IO.File.WriteAllText(FilePath, "");
            return Content("(cleared)");
        }

        string[] all = System.IO.File.ReadAllLines(FilePath);
        int n = Math.Clamp(lines, 1, 5000);
        int start = Math.Max(0, all.Length - n);

        return Content(string.Join("\n", all[start..]), "text/plain; charset=utf-8");
    }
}
