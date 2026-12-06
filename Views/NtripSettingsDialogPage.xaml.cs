using Mapper_v1.ViewModels;
using System.Windows.Controls;

namespace Mapper_v1.Views
{
    /// <summary>
    /// NTRIP Settings Dialog Page
    /// </summary>
    public partial class NtripSettingsDialogPage : Page
    {
        public NtripSettingsDialogPage(NtripSettingsDialogViewModel viewModel)
        {
            InitializeComponent();
            DataContext = viewModel;
        }
    }
}
