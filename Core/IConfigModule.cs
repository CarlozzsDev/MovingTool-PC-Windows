using ConfigStudio.Models;

namespace ConfigStudio.Core;

public interface IConfigModule
{
    string Id { get; }
    string DisplayName { get; }
    string ShortDescription { get; }
    string IconGlyph { get; }
    bool RequiresAdminForWrite { get; }
    int SortOrder { get; }
    bool ShowOnDashboard { get; }

    ModuleStatus GetStatus();
    object CreateViewModel();
}