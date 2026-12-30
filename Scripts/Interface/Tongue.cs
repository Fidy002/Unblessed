using System;
using System.Collections.Generic;
using System.Globalization;
using Godot;

namespace Unblessed;

/// The language of everything there is to read. In the code every text is English, and that is also its key in Texts/de.po.
/// Whatever is shown goes through Told, as late as possible: names that are saved or sent stay as they are.
/// A text that is not in the file is shown with "!!" before it as long as the game is not a finished one, and reported once.
public static class Tongue
{
    const string Remembered = "user://language.txt";
    static readonly (string Code, string Name)[] all = { ("de", "Deutsch"), ("en", "English") }; // the first one until somebody chooses

    static readonly Dictionary<string, string> told = new();
    static int now;
    static Translation words; // null: English

    /// As it calls itself.
    public static string Name => all[now].Name;

    static Tongue()
    {
        string kept = FileAccess.FileExists(Remembered) ? FileAccess.GetFileAsString(Remembered).Trim() : "";
        Speak(Mathf.Max(0, Array.FindIndex(all, l => l.Code == kept)));
    }

    public static void Next()
    {
        Speak((now + 1) % all.Length);
        using FileAccess file = FileAccess.Open(Remembered, FileAccess.ModeFlags.Write);
        file?.StoreString(all[now].Code);
    }

    static void Speak(int which)
    {
        now = which;
        TranslationServer.SetLocale(all[now].Code);
        words = all[now].Code == "en" ? null : GD.Load<Translation>($"res://Texts/{all[now].Code}.po");
        told.Clear();
    }

    /// In the language of the player.
    public static string Told(this string text)
    {
        if (words == null || string.IsNullOrEmpty(text)) return text;
        if (told.TryGetValue(text, out string known)) return known;
        string found = Wordless(text) ? text : words.GetMessage(text).ToString();
        if (found == "")
        {
            GD.PushError($"Not in Texts/{all[now].Code}.po: \"{text}\"");
            found = OS.IsDebugBuild() ? "!! " + text : text;
        }
        return told[text] = found;
    }

    /// For names that others add without a thought for this file: if it has none for it, this one is shown.
    public static string ToldOr(this string text, string otherwise) => words?.GetMessage(text).ToString() is { Length: > 0 } found && found != text ? found : otherwise;

    /// {0}, {1}: what is put in, as it is.
    public static string Told(this string text, params object[] put) => string.Format(CultureInfo.InvariantCulture, text.Told(), put);

    /// Something that is said, between the marks of his language.
    public static string Quoted(string text) => words == null ? $"\"{text}\"" : $"\u201E{text.Told()}\u201C";

    /// Names of buttons, numbers and signs are the same everywhere.
    static bool Wordless(string text)
    {
        int letters = 0, small = 0; // in a row
        foreach (char c in text)
        {
            letters = char.IsLetter(c) ? letters + 1 : 0;
            small = char.IsLower(c) ? small + 1 : 0;
            if (letters == 3 || small == 2) return false;
        }
        return true;
    }
}
