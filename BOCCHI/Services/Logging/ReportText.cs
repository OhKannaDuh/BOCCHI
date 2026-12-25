using System.Collections;
using System.Globalization;
using System.Reflection;
using System.Text;
using BOCCHI.Common.Config;
using Newtonsoft.Json.Linq;
using Ocelot.Config;

namespace BOCCHI.Services.Logging;

public static class ReportText
{
    private static readonly string[] TravelRows =
    [
        "UseMount", "UseFlight", "MountId", "UseSprint", "MinRunDistance", "MinMountDistance", "MaxWalkDistance",
        "MinimumGilReserve", "UsePaidTravelSavingsThreshold", "MinimumPaidTravelSavingsSeconds", "UseAetherytes",
        "MinimumTeleportDistance", "UseAethernet", "UseWarps", "UseChocoboPorter", "UseMountRoulette",
    ];

    // Never copy text settings: players can type anything, and the report is posted publicly.
    public static List<string> ChangedSettings(IConfiguration configuration)
    {
        List<string> changed = [];
        foreach (PropertyInfo section in typeof(IConfiguration).GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (!typeof(IAutoConfig).IsAssignableFrom(section.PropertyType) || section.GetValue(configuration) is not { } current)
            {
                continue;
            }

            object defaults = Activator.CreateInstance(section.PropertyType)!;
            foreach (PropertyInfo property in section.PropertyType.GetProperties(BindingFlags.Public | BindingFlags.Instance))
            {
                if (!property.CanRead || !property.CanWrite || property.GetIndexParameters().Length > 0)
                {
                    continue;
                }

                try
                {
                    object? value = property.GetValue(current);
                    if (!JToken.DeepEquals(ToToken(value), ToToken(property.GetValue(defaults))))
                    {
                        changed.Add($"{section.Name.Replace("Config", "")}.{property.Name}={DescribeValue(value)}");
                    }
                }
                catch
                {
                    // Skip a setting that can't be compared; the report must still be written.
                }
            }
        }

        return changed;
    }

    // Only these rows: the file also has other characters' ids.
    public static string TravelSettings(string json, string? characterJson)
    {
        StringBuilder text = new("MappingTheRealm travel settings\n");
        AddTravelRows(text, "General", JObject.Parse(json));
        if (characterJson != null)
        {
            AddTravelRows(text, "This character", JObject.Parse(characterJson));
        }

        return text.ToString();
    }

    public static string Scrub(string text, IReadOnlyList<string> privateTexts)
    {
        foreach (string privateText in privateTexts)
        {
            if (privateText.Length > 0)
            {
                text = text.Replace(privateText, "(hidden)", StringComparison.OrdinalIgnoreCase);
            }
        }

        return text;
    }

    private static void AddTravelRows(StringBuilder text, string title, JObject settings)
    {
        text.Append('\n').Append(title).Append(":\n");
        foreach (string row in TravelRows)
        {
            if (settings[row] is { } value)
            {
                text.Append("  ").Append(row).Append(": ").Append(value.ToString(Newtonsoft.Json.Formatting.None, [])).Append('\n');
            }
        }
    }

    private static JToken ToToken(object? value) => value == null ? JValue.CreateNull() : JToken.FromObject(value);

    private static string DescribeValue(object? value) => value switch
    {
        null => "none",
        bool b => b ? "on" : "off",
        string => "(text)",
        IEnumerable items => $"({items.Cast<object?>().Count()} items)",
        _ when value.GetType().IsPrimitive || value is Enum => string.Create(CultureInfo.InvariantCulture, $"{value}"),
        _ => "(changed)",
    };
}
