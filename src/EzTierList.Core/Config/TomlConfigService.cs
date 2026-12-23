using System.Text;
using System.Text.Json;
using Tomlyn;

namespace EzTierList.Core.Config;

public sealed class ConfigLoadResult
{
    public required AppConfig Config { get; init; }
    public string? WarningMessage { get; init; }
    public bool IsFallback { get; init; }
}

public sealed class TomlConfigService
{
    private const string HeaderComment =
        """
        # ez-tierlist configuration
        # Leave data_dir empty to use %LocalAppData%\ez-tierlist\data.
        # theme: "system" | "light" | "dark"
        # tile_size: "compact" | "medium" | "large"

        """;

    private static readonly TomlSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        PropertyNameCaseInsensitive = true,
        BlankLineBeforeTableHeaders = true
    };

    public string ConfigFilePath { get; }

    public TomlConfigService(string? configFilePath = null)
    {
        if (!string.IsNullOrWhiteSpace(configFilePath))
        {
            ConfigFilePath = Path.GetFullPath(configFilePath);
        }
        else
        {
            var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
            ConfigFilePath = Path.Combine(localAppData, "ez-tierlist", "config.toml");
        }
    }

    public ConfigLoadResult Load()
    {
        if (!File.Exists(ConfigFilePath))
        {
            var defaultConfig = AppConfig.CreateDefault();
            defaultConfig.Normalize();
            Save(defaultConfig);
            return new ConfigLoadResult
            {
                Config = defaultConfig,
                WarningMessage = null,
                IsFallback = false
            };
        }

        try
        {
            var content = File.ReadAllText(ConfigFilePath, Encoding.UTF8);
            var parsed = TomlSerializer.Deserialize<AppConfig>(content, SerializerOptions);
            if (parsed is null)
            {
                var fallback = AppConfig.CreateDefault();
                fallback.Normalize();
                return new ConfigLoadResult
                {
                    Config = fallback,
                    WarningMessage = "config.toml was empty or could not be parsed. Using defaults without modifying your file.",
                    IsFallback = true
                };
            }

            parsed.Normalize();
            return new ConfigLoadResult
            {
                Config = parsed,
                WarningMessage = null,
                IsFallback = false
            };
        }
        catch (Exception ex)
        {
            var fallback = AppConfig.CreateDefault();
            fallback.Normalize();
            return new ConfigLoadResult
            {
                Config = fallback,
                WarningMessage = $"Failed to parse config.toml ({ex.Message}). Using defaults without modifying your file.",
                IsFallback = true
            };
        }
    }

    public void Save(AppConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        config.Normalize();

        var dir = Path.GetDirectoryName(ConfigFilePath);
        if (!string.IsNullOrWhiteSpace(dir))
        {
            Directory.CreateDirectory(dir);
        }

        var body = TomlSerializer.Serialize(config, SerializerOptions);
        var fullContent = HeaderComment + body;
        if (!fullContent.EndsWith('\n'))
        {
            fullContent += Environment.NewLine;
        }

        var tempPath = ConfigFilePath + ".tmp";
        File.WriteAllText(tempPath, fullContent, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
        File.Move(tempPath, ConfigFilePath, overwrite: true);
    }

    public string ResolveDataDirectory(AppConfig config)
    {
        ArgumentNullException.ThrowIfNull(config);
        var raw = config.General?.DataDir;
        if (!string.IsNullOrWhiteSpace(raw))
        {
            var expanded = Environment.ExpandEnvironmentVariables(raw.Trim());
            return Path.GetFullPath(expanded);
        }

        var configDir = Path.GetDirectoryName(ConfigFilePath);
        if (!string.IsNullOrWhiteSpace(configDir))
        {
            return Path.Combine(configDir, "data");
        }

        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        return Path.Combine(localAppData, "ez-tierlist", "data");
    }
}
