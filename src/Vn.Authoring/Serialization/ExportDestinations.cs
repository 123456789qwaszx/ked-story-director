using Vn.Authoring.Strings;

namespace Vn.Authoring.Serialization;

public enum ExportFormat { Progression, DialogueYarn }

public static class ExportDestinations
{
    public static IReadOnlyList<ExportFormat> Formats { get; } = [ExportFormat.Progression, ExportFormat.DialogueYarn];

    public static string LabelOf(ExportFormat format) => format switch
    {
        ExportFormat.Progression => Msg.Export_ProgressionJSON,
        _ => Msg.Export_YarnDialogue
    };

}
