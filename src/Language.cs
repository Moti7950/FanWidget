using System.Globalization;

namespace FanWidget
{
    // Hebrew and English live side by side in the code, so a text can never exist in only one of them
    public static class L
    {
        public static bool Hebrew = System();
        static bool System() { return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "he"; }
        public static void Use(string code) { Hebrew = code == "he" || (code != "en" && System()); }
        public static string T(string he, string en) { return Hebrew ? he : en; }
    }
}
