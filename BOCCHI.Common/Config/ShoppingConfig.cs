using Dalamud.Interface;
using Ocelot.Config;
using Ocelot.Config.Fields;

namespace BOCCHI.Common.Config;

[Serializable]
[ConfigGroup("shopping", GroupOrder = 25, Heading = "activities", Icon = FontAwesomeIcon.ShoppingCart)]
public class ShoppingConfig : IAutoConfig
{
    [Checkbox(Switch = true, Order = 0, Section = "auto")]
    public bool EnableAutoShop { get; set; } = false;

    [IntRange(0, 9999, Order = 1, Section = "auto", Requires = nameof(EnableAutoShop))]
    public int SilverThreshold { get; set; } = 8000;

    [IntRange(0, 9999, Order = 2, Section = "auto", Requires = nameof(EnableAutoShop))]
    public int GoldThreshold { get; set; } = 0;
}
