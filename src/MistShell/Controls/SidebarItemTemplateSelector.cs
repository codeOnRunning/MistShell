using System.Windows;
using System.Windows.Controls;

namespace MistShell.Controls;

public sealed class SidebarItemTemplateSelector : DataTemplateSelector
{
    public DataTemplate? GroupTemplate { get; set; }
    public DataTemplate? ConnectionTemplate { get; set; }

    public override DataTemplate? SelectTemplate(object item, DependencyObject container)
        => item is MistShell.ViewModels.SidebarGroupItem ? GroupTemplate : ConnectionTemplate;
}
