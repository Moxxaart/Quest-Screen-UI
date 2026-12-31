using System.Text.Json;
using System.Text.RegularExpressions;
using EFT;
using BepInEx.Configuration;

namespace Moxxaart.Spt5;

internal static class ModLocale
{
    private static readonly Regex LanguageCode = new(@"^[a-z]{2,3}(-[a-z0-9]{2,8})*$");
    private static Dictionary<string, string> values = new(StringComparer.Ordinal);
    private static string? language;
    private static Action<Exception>? report;
    private static long nextCheck;
    private static readonly List<(string Category, string Title, string Help, ConfigurationManagerAttributes Tag)> settings = [];
    internal static string Language => language ?? "en";

    internal static void Initialize(Action<Exception> logError)
    {
        report = logError;
        Refresh();
    }

    internal static void Tick()
    {
        long now = Environment.TickCount64;
        if (now < nextCheck)
            return;
        nextCheck = now + 250;
        Refresh();
    }

    internal static ConfigDescription Describe(string category, string title, string help,
        Action<ConfigEntryBase>? drawer = null, bool? hideDefaultButton = null)
    {
        var tag = new ConfigurationManagerAttributes
        {
            CustomDrawer = drawer,
            HideDefaultButton = hideDefaultButton ?? (drawer == null ? (bool?)null : true)
        };
        settings.Add((category, title, help, tag));
        Translate(tag, category, title, help);
        return new ConfigDescription(Get(help), tags: [tag]);
    }

    internal static void Refresh()
    {
        string code = LocalizationManager._instance?.Culture?.ToLowerInvariant().Replace('_', '-') ?? "en";
        if (!LanguageCode.IsMatch(code))
            code = "en";
        if (language == code)
            return;

        string folder = Path.Combine(Path.GetDirectoryName(typeof(ModLocale).Assembly.Location)!, "locales");
        var strings = new Dictionary<string, string>(StringComparer.Ordinal);
        string baseLanguage = code.Split('-')[0];
        Read("en");
        if (baseLanguage != "en")
            Read(baseLanguage);
        if (code != baseLanguage)
            Read(code);
        values = strings;
        language = code;
        foreach (var setting in settings)
            Translate(setting.Tag, setting.Category, setting.Title, setting.Help);

        void Read(string locale)
        {
            string path = Path.Combine(folder, locale + ".json");
            if (!File.Exists(path))
                return;
            try
            {
                var file = JsonSerializer.Deserialize<Dictionary<string, string>>(File.ReadAllText(path));
                if (file != null)
                    foreach (var pair in file)
                        if (!string.IsNullOrWhiteSpace(pair.Value))
                            strings[pair.Key] = pair.Value;
            }
            catch (Exception error) when (error is IOException or UnauthorizedAccessException or JsonException)
            {
                report?.Invoke(error);
            }
        }
    }

    internal static string Get(string key) => values.GetValueOrDefault(key, key);

    private static void Translate(ConfigurationManagerAttributes tag, string category, string title, string help)
    {
        tag.Category = Get(category);
        tag.DispName = Get(title);
        tag.Description = Get(help);
    }

    private sealed class ConfigurationManagerAttributes
    {
        public string Category = "";
        public string DispName = "";
        public string Description = "";
        public Action<ConfigEntryBase>? CustomDrawer;
        public bool? HideDefaultButton;
    }
}
