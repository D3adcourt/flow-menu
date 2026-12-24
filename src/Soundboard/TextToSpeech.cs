using System;
using System.Collections;
using System.Diagnostics;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;
using UnityEngine.Networking;

namespace GTagMenu.Core
{
    /// <summary>
    /// Text to Speech. Windows makes the voice (System.Speech in PowerShell), Flow turns it into a clip
    /// and plays it like a soundboard sound: through your voice chat in a room, or on your speakers.
    /// </summary>
    public static class TextToSpeech
    {
        public static string Status { get; private set; } = "Ready";
        public static bool Speaking { get; private set; }
        private static int ticket;

        public static void Speak(string text, int rate = 0)
        {
            text = (text ?? "").Trim();
            if (text.Length == 0) { Status = "Type some words first"; return; }
            if (text.Length > 300) text = text.Substring(0, 300);
            var runner = GTagMenu.Plugin.Runner;
            if (runner == null) { Status = "Not ready yet"; return; }
            Stop();
            int mine = ++ticket;
            runner.StartCoroutine(SpeakFlow(text, Mathf.Clamp(rate, -5, 5), mine));
        }

        public static void Stop()
        {
            ticket++;
            Speaking = false;
            try { Soundboard.Stop(); } catch { }
            if (Status == "Speaking..." || Status == "Making the voice...") Status = "Ready";
        }

        private static IEnumerator SpeakFlow(string text, int rate, int mine)
        {
            string id = Guid.NewGuid().ToString("N");
            string dir = Path.Combine(Path.GetTempPath(), "flow_tts");
            string wav = Path.Combine(dir, id + ".wav");
            string script = Path.Combine(dir, id + ".ps1");
            string txt = Path.Combine(dir, id + ".txt");
            Speaking = true;
            Status = "Making the voice...";
            try
            {
                Directory.CreateDirectory(dir);
                File.WriteAllText(txt, text);
                // The text is read from a file, so quotes and symbols in it are safe.
                string ps =
                    "Add-Type -AssemblyName System.Speech\n" +
                    "$s = New-Object System.Speech.Synthesis.SpeechSynthesizer\n" +
                    "$s.Rate = " + rate + "\n" +
                    "$s.Volume = 100\n" +
                    "$t = Get-Content -Raw -LiteralPath '" + txt.Replace("'", "''") + "'\n" +
                    "$s.SetOutputToWaveFile('" + wav.Replace("'", "''") + "')\n" +
                    "$s.Speak($t)\n" +
                    "$s.Dispose()\n";
                File.WriteAllText(script, ps);

                var task = Task.Run(() =>
                {
                    try
                    {
                        var psi = new ProcessStartInfo("powershell.exe",
                            "-NoProfile -ExecutionPolicy Bypass -WindowStyle Hidden -File \"" + script + "\"")
                        { UseShellExecute = false, CreateNoWindow = true, RedirectStandardError = true, RedirectStandardOutput = true };
                        using (var p = Process.Start(psi))
                        {
                            if (p == null) return "PowerShell did not start";
                            p.StandardError.ReadToEnd();
                            if (!p.WaitForExit(15000)) { try { p.Kill(); } catch { } return "The voice took too long"; }
                            return p.ExitCode == 0 ? "" : "PowerShell error " + p.ExitCode;
                        }
                    }
                    catch (Exception e) { return e.Message; }
                });

                while (!task.IsCompleted) yield return null;
                if (mine != ticket) yield break;
                string err = task.IsCompleted ? task.Result : "Cancelled";
                if (!string.IsNullOrEmpty(err)) { Status = "TTS failed: " + err; Speaking = false; yield break; }
                if (!File.Exists(wav)) { Status = "TTS failed: no audio was made"; Speaking = false; yield break; }

                string uri = new Uri(wav).AbsoluteUri;
                using (var req = UnityWebRequestMultimedia.GetAudioClip(uri, AudioType.WAV))
                {
                    req.timeout = 10;
                    yield return req.SendWebRequest();
                    if (mine != ticket) yield break;
                    if (req.result != UnityWebRequest.Result.Success)
                    {
                        Status = "TTS failed: " + req.error;
                        Speaking = false;
                        yield break;
                    }
                    AudioClip clip = DownloadHandlerAudioClip.GetContent(req);
                    if (clip == null) { Status = "TTS failed: empty clip"; Speaking = false; yield break; }
                    clip.name = "Flow TTS";
                    float secs = clip.length;
                    Status = "Speaking...";
                    Soundboard.PlayClip("tts", clip);
                    yield return new WaitForSeconds(secs + 0.2f);
                    if (mine != ticket) yield break;
                }
                Status = "Ready";
                Speaking = false;
            }
            finally
            {
                if (mine == ticket) { if (Speaking && Status == "Speaking...") Status = "Ready"; Speaking = false; }
                try { File.Delete(wav); File.Delete(script); File.Delete(txt); } catch { }
            }
        }
    }
}
