using System;
using System.Windows;

namespace ForexZoneFinder.Windows
{
    public partial class G8StrengthIndexWindow : Window
    {
        public DateTime SelectedStartDate { get; private set; }
        public DateTime SelectedEndDate { get; private set; }

        public G8StrengthIndexWindow()
        {
            InitializeComponent();

            // Start defaults to 7 days ago, End to today, same
            // "reasonable default, user can override" shape as
            // SimulateEndDateWindow pre-filling from whatever's
            // currently active, here there's nothing active to
            // restore, so it's always today-minus-7..today on open.
            StartDatePicker.SelectedDate = DateTime.Today.AddDays(-7);
            EndDatePicker.SelectedDate = DateTime.Today;
        }

        private void RunButton_Click(object sender, RoutedEventArgs e)
        {
            if (StartDatePicker.SelectedDate == null)
            {
                ValidationTextBlock.Text = "Pick a start date first.";
                return;
            }
            if (EndDatePicker.SelectedDate == null)
            {
                ValidationTextBlock.Text = "Pick an end date first.";
                return;
            }

            DateTime startDate = StartDatePicker.SelectedDate.Value.Date;
            DateTime endDate = EndDatePicker.SelectedDate.Value.Date;

            if (endDate > DateTime.Today)
            {
                ValidationTextBlock.Text = "End date can't be in the future.";
                return;
            }
            if (startDate > endDate)
            {
                ValidationTextBlock.Text = "Start date must be on or before the end date.";
                return;
            }

            SelectedStartDate = startDate;
            SelectedEndDate = endDate;
            DialogResult = true;
        }

        private void CancelButton_Click(object sender, RoutedEventArgs e) => DialogResult = false;
    }
}
