using System;
using Microsoft.Xaml.Behaviors.Core;
using QC_Management.ViewModels;
using System.Windows.Forms;

namespace QC_Management.Models
{
    public class ResultReView : BaseViewModel
    {
        public DateTime? AcceptedExpiredLotRunDate { get; set; }
        public DateTime? AcceptedExpiredLotExpirationDate { get; set; }
        public bool HasExpiredLotWarning => AcceptedExpiredLotRunDate.HasValue;
        public int? id { get; set; }
        public string TestName { get; set; }

        private string? _TempResult;
        public string? TempResult
        {
            get => _TempResult;
            set
            {
                _TempResult = value;
                OnPropertyChanged();
                //CheckIfOutOfRange();
            }
        }


        public int? ResultType { get; set; }
        public Test? Test { get; set; }
        public string? LOT { get; set; }
        public int idTest { get; set; }
        public string? MeanApp { get; set; }
        public string? QualitativeMean { get; set; }
        public double? SdApp { get; set; }
        public double? MeanNSX { get; set; }
        public double? SdNSX { get; set; }
        public double? Min { get; set; }
        public double? Max { get; set; }
        public string? Comment { get; set; }

        // New: store detected Westgard rule / error directly on the view item
        private string? _WestgardRule;
        public string? WestgardRule
        {
            get => _WestgardRule;
            set
            {
                _WestgardRule = value;
                OnPropertyChanged();
            }
        }

        private bool _isOutRange;
        public bool isOutRange
        {
            get => _isOutRange;
            set
            {
                _isOutRange = value;
                OnPropertyChanged();
            }
        }

        // NEW CHECKBOX FLAGS for UI
        private bool _isReagentReplaced;
        public bool IsReagentReplaced
        {
            get => _isReagentReplaced;
            set
            {
                _isReagentReplaced = value;
                OnPropertyChanged();
            }
        }

        private bool _isReagentLotChanged;
        public bool IsReagentLotChanged
        {
            get => _isReagentLotChanged;
            set
            {
                _isReagentLotChanged = value;
                OnPropertyChanged();
            }
        }

        private bool _isCalLotChanged;
        public bool IsCalLotChanged
        {
            get => _isCalLotChanged;
            set
            {
                _isCalLotChanged = value;
                OnPropertyChanged();
            }
        }

        public virtual ControlInfoDetail IdControlDetailNavigation { get; set; } = null!;
    }
}
