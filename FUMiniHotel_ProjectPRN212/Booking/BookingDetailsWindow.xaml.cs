using BusinessObjects;
using DataAccessLayer;
using Microsoft.EntityFrameworkCore;
using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace FUMiniHotel_ProjectPRN212.Booking
{
    public partial class BookingDetailsWindow : Window
    {
        private readonly BookingDAO _bookingDao = new BookingDAO();
        private BusinessObjects.Booking _booking;

        public BookingDetailsWindow(BusinessObjects.Booking booking)
        {
            InitializeComponent();
            _booking = booking;
            LoadBookingData();
        }

        private void LoadBookingData()
        {
            try
            {
                // Reload booking from database to get latest data
                using (var context = new BusinessObjects.FuminiHotelProjectPrn212Context())
                {
                    _booking = context.Bookings
                        .Include(b => b.Customer)
                        .Include(b => b.BookingDetails)
                            .ThenInclude(bd => bd.Room)
                                .ThenInclude(r => r.RoomType)
                        .Include(b => b.BookingServices)
                            .ThenInclude(bs => bs.Service)
                        .FirstOrDefault(b => b.BookingId == _booking.BookingId);
                }

                if (_booking == null)
                {
                    MessageBox.Show("Không tìm thấy đặt phòng.", "Lỗi", MessageBoxButton.OK, MessageBoxImage.Error);
                    this.Close();
                    return;
                }

                // Set the main booking info as DataContext
                this.DataContext = _booking;

                // Load and display room booking details
                var roomDetails = _bookingDao.GetBookingDetails(_booking.BookingId);
                dgBookingDetails.ItemsSource = roomDetails;

                // Load and display service booking details
                var serviceDetails = _bookingDao.GetBookingServices(_booking.BookingId);
                dgBookingServices.ItemsSource = serviceDetails;

                // Calculate and display total price (if not already bound)
                // This is optional since we're already binding to TotalPrice
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Lỗi khi tải dữ liệu đặt phòng: {ex.Message}",
                              "Lỗi",
                              MessageBoxButton.OK,
                              MessageBoxImage.Error);
            }
        }

        private void CancelRoom_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var button = sender as System.Windows.Controls.Button;
                if (button?.Tag == null)
                {
                    MessageBox.Show("Không thể xác định phòng cần hủy.", "Lỗi", 
                        MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                int bookingDetailId = Convert.ToInt32(button.Tag);

                // Confirm cancellation
                var result = MessageBox.Show(
                    "Bạn có chắc chắn muốn hủy phòng này? Hành động này sẽ hủy tất cả dịch vụ kèm theo và cập nhật hóa đơn.",
                    "Xác nhận hủy phòng",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning);

                if (result == MessageBoxResult.Yes)
                {
                    bool success = _bookingDao.CancelRoom(bookingDetailId);
                    if (success)
                    {
                        MessageBox.Show("Hủy phòng thành công!", "Thông báo", 
                            MessageBoxButton.OK, MessageBoxImage.Information);
                        
                        // Reload data to reflect changes
                        LoadBookingData();
                        
                        // Notify parent window if needed (for CustomerBookingHistory refresh)
                        this.DialogResult = true;
                    }
                    else
                    {
                        MessageBox.Show("Hủy phòng thất bại!", "Lỗi", 
                            MessageBoxButton.OK, MessageBoxImage.Error);
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Lỗi khi hủy phòng: {ex.Message}", "Lỗi", 
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void CancelService_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var button = sender as System.Windows.Controls.Button;
                if (button?.Tag == null)
                {
                    MessageBox.Show("Không thể xác định dịch vụ cần hủy.", "Lỗi", 
                        MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                int bookingServiceId = Convert.ToInt32(button.Tag);

                // Confirm cancellation
                var result = MessageBox.Show(
                    "Bạn có chắc chắn muốn hủy dịch vụ này? Phòng đặt sẽ được giữ nguyên.",
                    "Xác nhận hủy dịch vụ",
                    MessageBoxButton.YesNo,
                    MessageBoxImage.Warning);

                if (result == MessageBoxResult.Yes)
                {
                    bool success = _bookingDao.CancelService(bookingServiceId);
                    if (success)
                    {
                        MessageBox.Show("Hủy dịch vụ thành công!", "Thông báo", 
                            MessageBoxButton.OK, MessageBoxImage.Information);
                        
                        // Reload data to reflect changes
                        LoadBookingData();
                        
                        // Notify parent window if needed (for CustomerBookingHistory refresh)
                        this.DialogResult = true;
                    }
                    else
                    {
                        MessageBox.Show("Hủy dịch vụ thất bại!", "Lỗi", 
                            MessageBoxButton.OK, MessageBoxImage.Error);
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Lỗi khi hủy dịch vụ: {ex.Message}", "Lỗi", 
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void BtnAddService_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var dialog = new AddServiceToBookingDialog();
                if (dialog.ShowDialog() == true)
                {
                    bool success = _bookingDao.AddServiceToBooking(
                        _booking.BookingId, 
                        dialog.ServiceId, 
                        dialog.Quantity);

                    if (success)
                    {
                        MessageBox.Show("Thêm dịch vụ thành công!", "Thông báo", 
                            MessageBoxButton.OK, MessageBoxImage.Information);
                        
                        // Reload data to reflect changes
                        LoadBookingData();
                        
                        // Notify parent window if needed
                        this.DialogResult = true;
                    }
                    else
                    {
                        MessageBox.Show("Thêm dịch vụ thất bại!", "Lỗi", 
                            MessageBoxButton.OK, MessageBoxImage.Error);
                    }
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Lỗi khi thêm dịch vụ: {ex.Message}", "Lỗi", 
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void EditService_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                var button = sender as Button;
                if (button?.Tag == null)
                {
                    MessageBox.Show("Không thể xác định dịch vụ cần sửa.", "Lỗi", 
                        MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                var bookingService = button.Tag as BookingService;
                if (bookingService == null)
                {
                    MessageBox.Show("Không tìm thấy thông tin dịch vụ.", "Lỗi", 
                        MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                // Open dialog in edit mode
                var dialog = new AddServiceToBookingDialog(
                    bookingService.BookingServiceId,
                    bookingService.ServiceId,
                    bookingService.Quantity);

                if (dialog.ShowDialog() == true)
                {
                    // Check if service changed or just quantity
                    if (dialog.ServiceId != bookingService.ServiceId)
                    {
                        // Service changed - need to remove old and add new
                        bool cancelSuccess = _bookingDao.CancelService(bookingService.BookingServiceId);
                        if (cancelSuccess)
                        {
                            bool addSuccess = _bookingDao.AddServiceToBooking(
                                _booking.BookingId,
                                dialog.ServiceId,
                                dialog.Quantity);

                            if (!addSuccess)
                            {
                                MessageBox.Show("Đổi dịch vụ thất bại!", "Lỗi", 
                                    MessageBoxButton.OK, MessageBoxImage.Error);
                                return;
                            }
                        }
                        else
                        {
                            MessageBox.Show("Không thể xóa dịch vụ cũ!", "Lỗi", 
                                MessageBoxButton.OK, MessageBoxImage.Error);
                            return;
                        }
                    }
                    else
                    {
                        // Only quantity changed - update quantity
                        bool success = _bookingDao.UpdateServiceQuantity(
                            bookingService.BookingServiceId,
                            dialog.Quantity);

                        if (!success)
                        {
                            MessageBox.Show("Cập nhật số lượng thất bại!", "Lỗi", 
                                MessageBoxButton.OK, MessageBoxImage.Error);
                            return;
                        }
                    }

                    MessageBox.Show("Cập nhật dịch vụ thành công!", "Thông báo", 
                        MessageBoxButton.OK, MessageBoxImage.Information);
                    
                    // Reload data to reflect changes
                    LoadBookingData();
                    
                    // Notify parent window if needed
                    this.DialogResult = true;
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Lỗi khi sửa dịch vụ: {ex.Message}", "Lỗi", 
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void btnClose_Click(object sender, RoutedEventArgs e)
        {
            this.Close();
        }
    }
}