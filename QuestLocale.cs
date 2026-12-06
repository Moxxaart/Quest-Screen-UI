using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using EFT;
using Newtonsoft.Json;

namespace QuestScreenUI
{
    internal static class QuestLocale
    {
        private const string English = "en";
        private static readonly Regex CultureName = new Regex(@"^[a-z]{2,3}(?:-[a-z0-9]{2,8})*$");
        private static Dictionary<string, string> strings = new Dictionary<string, string>(StringComparer.Ordinal);
        private static string? currentLanguage;

        internal static void Refresh()
        {
            string language = Normalize(LocalizationManager._instance?.Culture);
            if (language == currentLanguage)
                return;

            var folder = Path.Combine(Path.GetDirectoryName(typeof(QuestLocale).Assembly.Location)!, "locales");
            strings = Load(language, folder);
            currentLanguage = language;
        }

        internal static string Get(string key) => strings.TryGetValue(key, out var value) ? value : key;

        private static string Normalize(string? culture)
        {
            string code = culture?.Trim().ToLowerInvariant().Replace('_', '-') ?? "";
            return CultureName.IsMatch(code) ? code : English;
        }

        private static Dictionary<string, string> Load(string? culture, string folder)
        {
            var result = new Dictionary<string, string>(StringComparer.Ordinal);
            string language = Normalize(culture);
            int split = language.IndexOf('-');
            string baseLanguage = split < 0 ? language : language.Substring(0, split);

            ReadLocale(English, folder, result);
            if (baseLanguage != English)
                ReadLocale(baseLanguage, folder, result);
            if (language != baseLanguage)
                ReadLocale(language, folder, result);
            return result;
        }

        private static void ReadLocale(string language, string folder, Dictionary<string, string> result)
        {
            using var bundled = typeof(QuestLocale).Assembly.GetManifestResourceStream($"QuestScreenUI.locales.{language}.json");
            if (bundled != null)
            {
                using var reader = new StreamReader(bundled);
                Merge(reader.ReadToEnd(), result);
            }

            string external = Path.Combine(folder, language + ".json");
            if (!File.Exists(external))
                return;

            try
            {
                Merge(File.ReadAllText(external), result);
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
            {
                Plugin.Report(new InvalidOperationException($"Could not read Quest Screen UI locale {language}.", error));
            }
        }

        private static void Merge(string json, Dictionary<string, string> result)
        {
            var values = JsonConvert.DeserializeObject<Dictionary<string, string?>>(json);
            if (values == null)
                return;

            foreach (var pair in values)
            {
                if (!string.IsNullOrWhiteSpace(pair.Value))
                    result[pair.Key] = pair.Value!;
            }
        }
    }
}
