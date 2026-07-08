using System.Windows;
using System.Windows.Controls;
using Mapper_v1.ViewModels;
using Mapper_v1.Core.Models.Devices;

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
