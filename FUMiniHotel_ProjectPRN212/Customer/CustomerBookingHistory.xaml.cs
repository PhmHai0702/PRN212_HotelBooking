using BusinessObjects;
using DataAccessLayer;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace FUMiniHotel_ProjectPRN212.Customer
{
    public partial class CustomerBookingHistory : Page
    {
        private readonly BookingDAO _bookingDao;
        private readonly int _customerId;

        public CustomerBookingHistory(int customerId)
        {
            InitializeComponent();
            _customerId = customerId;
            _bookingDao = new BookingDAO();
            LoadBookings();
        }

        private void LoadBookings()
        {
            try
            {
                var bookings = _bookingDao.GetCustomerBookings(_customerId);
                dgBookings.ItemsSource = bookings;
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Lỗi khi tải lịch sử đặt phòng: {ex.Message}", 
                    "Lỗi", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void ViewDetails_Click(object sender, RoutedEventArgs e)
        {
            var selectedBooking = dgBookings.SelectedItem as BusinessObjects.Booking;
            if (selectedBooking != null)
            {
                var detailsWindow = new FUMiniHotel_ProjectPRN212.Booking.BookingDetailsWindow(selectedBooking);
                bool? result = detailsWindow.ShowDialog();
                
                // Reload bookings if any cancellation occurred
                if (result == true)
                {
                    LoadBookings();
                }
            }
            else
            {
                MessageBox.Show("Vui lòng chọn một đặt phòng để xem chi tiết.", 
                    "Thông báo", MessageBoxButton.OK, MessageBoxImage.Information);
            }
        }
    }
}

