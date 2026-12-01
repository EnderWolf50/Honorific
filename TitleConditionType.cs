using System.ComponentModel;

namespace Honorific; 

public enum TitleConditionType {
    None,
    
    [Description("Class / Job")]
    ClassJob,
    
    [Description("Role")]
    JobRole,
    
    [Description("Gear Set")]
    GearSet,
    
    [Description("Original Title")]
    Title,
    
    [Description("Location")]
    Location,
}

public static class TitleConditionTypeExtensions {
    public static string GetDisplayName(this TitleConditionType condition) => condition switch {
        TitleConditionType.None => Loc.T("None"),
        TitleConditionType.ClassJob => Loc.T("Class / Job"),
        TitleConditionType.JobRole => Loc.T("Role"),
        TitleConditionType.GearSet => Loc.T("Gear Set"),
        TitleConditionType.Title => Loc.T("Original Title"),
        TitleConditionType.Location => Loc.T("Location"),
        _ => condition.ToString(),
    };
}
