// Your own themes: sharing them as a code, taking someone else's, keeping and removing them
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

static class ThemeTests
{
    const string Rest = "-161821-222533-2C2F3F-705CFF-00D6FF";

    public static void Run()
    {
        Settings.Load();
        foreach (var t in Themes.All.Concat(Themes.Seasonal))
        {
            var back = ThemeShare.Read("try this " + ThemeShare.Code(t) + " it's nice");
            Check.That(
                t.Name + " can be shared",
                back != null && ThemeShare.Code(back) == ThemeShare.Code(t) && ThemeShare.Problem(t) == null
            );
        }
        foreach (
            var wrong in new[]
            {
                null,
                "",
                "netbeast-theme:A:0D0E14-161821",
                "netbeast-theme:A:GGGGGG" + Rest,
                "netbeast-theme:A:0D0E14" + Rest + "12",
            }
        )
            Check.That("not a theme: " + (wrong ?? "nothing"), ThemeShare.Read(wrong) == null);
        var odd = ThemeShare.Read("NETBEAST-THEME:My|=\u202E cool   theme with a very long name indeed:0d0e14" + Rest);
        Check.That("an odd name is tidied: " + odd.Name, odd.Name.Length <= 24 && !odd.Name.Any(c => "|=:\u202E".Contains(c)));
        Check.That("too bright to read is refused", ThemeShare.Problem(ThemeShare.Read("netbeast-theme:White:FFFFFF" + Rest)) != null);

        var mine = ThemeShare.Add(ThemeShare.Read("netbeast-theme:Crimson:0D0E14" + Rest), null);
        Check.That("a taken name gets a number: " + mine.Name, mine.Name == "Crimson 2");
        ThemeShare.Add(ThemeShare.Read(ThemeShare.Code(mine)), null);
        Check.That("the same one twice stays one", ThemeShare.Mine().Count == 1);
        Settings.Theme = "Crimson 2";
        Settings.Save();
        Settings.MyThemes = new List<string>();
        Settings.Load();
        Check.That("kept in the settings", ThemeShare.Mine().Count == 1 && Themes.Find("Crimson 2").Name == "Crimson 2");
        var ocean = ThemeShare.Add(ThemeShare.Read("netbeast-theme:Ocean Night:06121C-0C1E2C-14304A-1E4260-00B4D8-90E0EF"), mine);
        Check.That("renamed while it's used: still used", Settings.Theme == "Ocean Night" && ThemeShare.Mine().Count == 1);
        ThemeShare.Remove(ocean);
        Check.That("removed: back to the first theme", Themes.Find(Settings.Theme) == Themes.All[0]);
        int added = 0;
        for (int i = 0; i < 70; i++)
            try
            {
                ThemeShare.Add(
                    new ThemePreset("T", Color.FromArgb(i, 0, 0), Color.Black, Color.Black, Color.Black, Color.Red, Color.Blue),
                    null
                );
                added++;
            }
            catch (Exception) { }
        Check.That("at most 60: " + added, added == 60 && ThemeShare.Mine().Count == 60);
    }
}
