using System.ComponentModel.DataAnnotations;

namespace FinalProject.ViewModels
{
    public class StoreHourViewModel
    {
        public DayOfWeek DayOfWeek { get; set; }

        public bool IsClosed { get; set; } = true;

        public TimeOnly? OpenTime { get; set; }

        public TimeOnly? CloseTime { get; set; }
    }
}