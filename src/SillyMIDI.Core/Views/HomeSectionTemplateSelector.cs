using Avalonia.Controls;
using Avalonia.Controls.Templates;
using SillyMIDI.ViewModels;

namespace SillyMIDI.Views;

public sealed class HomeSectionTemplateSelector : IDataTemplate
{
    public IDataTemplate? WrapTemplate { get; set; }
    public IDataTemplate? HorizontalTemplate { get; set; }

    public Control? Build(object? param)
    {
        if (param is RecommendationSectionViewModel section)
        {
            var template = section.UseWrapLayout ? WrapTemplate : HorizontalTemplate;
            return template?.Build(section);
        }

        return null;
    }

    public bool Match(object? data) => data is RecommendationSectionViewModel;
}
