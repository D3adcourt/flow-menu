using System;

namespace GTagMenu.UI
{
    /// <summary>Asks for a line of text on the hand menu's keyboard (a message, a notice), then hands it back.</summary>
    public static class TextEntry
    {
        public static bool Active { get; private set; }
        public static string Prompt { get; private set; } = "";
        public static string Text { get; private set; } = "";
        private static int max;
        private static Action<string> done;

        public static void Ask(string prompt, int maxLength, Action<string> onDone)
        {
            Prompt = prompt; Text = ""; max = maxLength; done = onDone; Active = true;
        }

        public static void Cancel() { Active = false; done = null; }

        /// <summary>A key from the hand keyboard (HandKeyboard.Delete / Clear / Done / Space or a letter).</summary>
        public static void Key(string key)
        {
            switch (key)
            {
                case HandKeyboard.Delete: if (Text.Length > 0) Text = Text.Substring(0, Text.Length - 1); break;
                case HandKeyboard.Clear: Text = ""; break;
                case HandKeyboard.Space: if (Text.Length < max) Text += " "; break;
                case HandKeyboard.Done:
                    var d = done; string t = Text.Trim();
                    Active = false; done = null;
                    if (t.Length > 0) d?.Invoke(t);
                    break;
                default: if (Text.Length < max) Text += Text.Length == 0 ? key.ToUpperInvariant() : key.ToLowerInvariant(); break;
            }
        }
    }
}
