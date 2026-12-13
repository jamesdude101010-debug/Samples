using PocketPDF.Core.Settings;

namespace PocketPDF.Presentation.Services;

public interface IThemeService
{
    void Apply(ThemePreference preference);
}
