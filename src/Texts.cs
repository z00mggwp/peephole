using System;
using System.Collections.Generic;
using System.Globalization;

namespace Peephole
{
    public static class Texts
    {
        public static string Language = Default;

        public static string Default { get { return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "tr" ? "tr" : "en"; } }

        private static readonly Dictionary<string, string[]> all = new Dictionary<string, string[]>
        {
            { "nobody", new[] { "Nobody is watching or listening", "Kimse izlemiyor, kimse dinlemiyor" } },
            { "nobodyHint", new[] { "Peephole tells you as soon as a program uses your microphone or camera.", "Bir program mikrofonunu ya da kameranı kullandığı anda Peephole haber verir." } },
            { "nowMicrophone", new[] { "{0} is listening", "{0} dinliyor" } },
            { "nowCamera", new[] { "{0} is watching", "{0} izliyor" } },
            { "nowBoth", new[] { "{0} is watching and listening", "{0} izliyor ve dinliyor" } },
            { "nowSeveral", new[] { "{0} programs are watching or listening", "{0} program izliyor ya da dinliyor" } },
            { "since", new[] { "Since {0}, for {1}", "{0} saatinden beri, {1}" } },
            { "Microphone", new[] { "Microphone", "Mikrofon" } },
            { "Camera", new[] { "Camera", "Kamera" } },
            { "Location", new[] { "Location", "Konum" } },
            { "Screen", new[] { "Screen", "Ekran" } },
            { "day", new[] { "24 hours", "24 saat" } },
            { "week", new[] { "7 days", "7 gün" } },
            { "month", new[] { "30 days", "30 gün" } },
            { "now", new[] { "now", "şimdi" } },
            { "inUse", new[] { "in use now", "şu an kullanıyor" } },
            { "endUnknown", new[] { "end unknown", "bitişi bilinmiyor" } },
            { "empty", new[] { "No program has used any of this in that time.", "Bu süre içinde hiçbir program bunları kullanmadı." } },
            { "today", new[] { "Today", "Bugün" } },
            { "yesterday", new[] { "Yesterday", "Dün" } },
            { "times", new[] { "{0} times", "{0} kez" } },
            { "once", new[] { "once", "1 kez" } },
            { "trust", new[] { "No alerts for this", "Bunun için uyarma" } },
            { "distrust", new[] { "Alert me again", "Yine uyar" } },
            { "folder", new[] { "Show file", "Dosyayı göster" } },
            { "alerts", new[] { "Alerts", "Uyarılar" } },
            { "alertsAll", new[] { "Every time", "Her seferinde" } },
            { "alertsNew", new[] { "Only new programs", "Yalnızca yeni programlar" } },
            { "alertsOff", new[] { "Off", "Kapalı" } },
            { "autostart", new[] { "Start with Windows", "Windows ile başlat" } },
            { "permissions", new[] { "Permissions in Windows", "Windows izinleri" } },
            { "clear", new[] { "Delete history", "Geçmişi sil" } },
            { "clearSure", new[] { "Really delete it?", "Gerçekten silinsin mi?" } },
            { "oddTemp", new[] { "runs from a temporary folder", "geçici klasörden çalışıyor" } },
            { "oddDownloads", new[] { "runs from the downloads folder", "indirilenler klasöründen çalışıyor" } },
            { "oddBin", new[] { "is in the recycle bin", "geri dönüşüm kutusunda" } },
            { "oddGone", new[] { "the file does not exist any more", "dosyası artık yok" } },
            { "alertMicrophone", new[] { "{0} has started to use your microphone", "{0} mikrofonunu kullanmaya başladı" } },
            { "alertCamera", new[] { "{0} has started to use your camera", "{0} kameranı kullanmaya başladı" } },
            { "stillHere", new[] { "Peephole keeps watch here. Right-click to quit.", "Peephole burada nöbette. Çıkmak için sağ tıkla." } },
            { "openWindow", new[] { "Open", "Aç" } },
            { "quit", new[] { "Quit", "Çık" } },
            { "language", new[] { "Türkçe", "English" } },
            { "seconds", new[] { "{0} s", "{0} sn" } },
            { "minutes", new[] { "{0} min", "{0} dk" } },
            { "hours", new[] { "{0} h {1} min", "{0} sa {1} dk" } }
        };

        public static IEnumerable<string> Keys { get { return all.Keys; } }

        public static string Get(string key, params object[] with)
        {
            string text = all[key][Language == "tr" ? 1 : 0];
            return with.Length == 0 ? text : string.Format(text, with);
        }

        public static CultureInfo Culture { get { return CultureInfo.GetCultureInfo(Language == "tr" ? "tr-TR" : "en-GB"); } }

        public static string Length(TimeSpan time)
        {
            if (time.TotalSeconds < 60) return Get("seconds", (int)time.TotalSeconds);
            if (time.TotalMinutes < 60) return Get("minutes", (int)time.TotalMinutes);
            return Get("hours", (int)time.TotalHours, time.Minutes);
        }

        public static string When(DateTime utc, DateTime nowUtc)
        {
            var time = utc.ToLocalTime();
            int days = (nowUtc.ToLocalTime().Date - time.Date).Days;
            string clock = time.ToString("HH:mm", Culture);
            return days == 0 ? Get("today") + " " + clock : days == 1 ? Get("yesterday") + " " + clock : time.ToString("d MMM", Culture) + " " + clock;
        }
    }
}
