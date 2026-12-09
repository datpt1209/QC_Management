namespace QC_Management.ViewModels
{
    public class SystemOverviewViewModel : BaseViewModel
    {
        public MainViewModel Main { get; }
        public SystemOverviewViewModel(MainViewModel main) { Main = main; }
    }
}
