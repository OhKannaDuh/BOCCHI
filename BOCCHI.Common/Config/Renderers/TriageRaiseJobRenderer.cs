using BOCCHI.Common.Config.Fields;
using BOCCHI.Common.UI;
using Ocelot.Config.Renderers;
using Ocelot.Extensions;
using Ocelot.Services.Translation;
using System.Reflection;

namespace BOCCHI.Common.Config.Renderers;

public sealed class TriageRaiseJobRenderer : IFieldRenderer<TriageRaiseJobAttribute>
{
    private const string ChemistKey = "config.automator.fields.preferred_triage_raise_job.chemist";

    private const string WhiteMageKey = "config.automator.fields.preferred_triage_raise_job.white_mage";

    public bool Render(object target, PropertyInfo prop, TriageRaiseJobAttribute attr, Type owner, ITranslator translator)
    {
        if (prop.PropertyType != typeof(TriageRaiseJobPreference))
        {
            throw new InvalidOperationException(
                $"[TriageRaiseJobRenderer] must be used on {nameof(TriageRaiseJobPreference)} properties. "
                + $"{prop.DeclaringType?.Name}.{prop.Name} is {prop.PropertyType.Name}.");
        }

        var value = (TriageRaiseJobPreference)(prop.GetValue(target) ?? TriageRaiseJobPreference.PhantomChemist);
        int index = value == TriageRaiseJobPreference.PhantomWhiteMage ? 1 : 0;
        bool changed = BocchiUi.ComboRow(
            prop.Label(owner, translator),
            ref index,
            [translator.T(ChemistKey), translator.T(WhiteMageKey)],
            prop.Help(owner, translator),
            prop.DisabledHelp(owner, translator));
        value = index == 1 ? TriageRaiseJobPreference.PhantomWhiteMage : TriageRaiseJobPreference.PhantomChemist;

        if (changed)
        {
            prop.SetValue(target, value);
        }

        return changed;
    }
}
