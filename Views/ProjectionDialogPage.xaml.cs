using Mapper_v1.ViewModels;
using System.Windows.Controls;

namespace Mapper_v1.Views
{
    /// <summary>
    /// Interaction logic for ProjectionDialogPage.xaml
    /// </summary>
    public partial class ProjectionDialogPage : Page
    {
        public ProjectionDialogPage(ProjectionDialogViewModel viewModel)
        {
            DataContext = viewModel;
            InitializeComponent();
        }
    }
}
