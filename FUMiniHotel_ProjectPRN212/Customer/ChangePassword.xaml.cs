using BusinessObjects;
using Services;
using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace FUMiniHotel_ProjectPRN212.Customer
{
    public partial class ChangePassword : Page
    {
        private readonly IUserService _userService;
        private readonly ICustomerService _customerService;
        private readonly int _customerId;

        public ChangePassword(int customerId)
        {
            InitializeComponent();
            _customerId = customerId;
            _userService = new UserService();
            _customerService = new CustomerService();
        }

        private void btnChangePassword_Click(object sender, RoutedEventArgs e)
        {
            string oldPassword = txtOldPassword.Password;
            string newPassword = txtNewPassword.Password;
            string confirmPassword = txtConfirmPassword.Password;

            if (string.IsNullOrWhiteSpace(oldPassword))
            {
                MessageBox.Show("Vui lòng nhập mật khẩu hiện tại!", 
                    "Lỗi", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            if (string.IsNullOrWhiteSpace(newPassword))
            {
                MessageBox.Show("Vui lòng nhập mật khẩu mới!", 
                    "Lỗi", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            if (newPassword != confirmPassword)
            {
                MessageBox.Show("Mật khẩu mới và xác nhận mật khẩu không khớp!", 
                    "Lỗi", MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            try
            {
                var customer = _customerService.GetCustomerById(_customerId);
                if (customer == null || customer.UserId == null)
                {
                    MessageBox.Show("Không tìm thấy thông tin tài khoản!", 
                        "Lỗi", MessageBoxButton.OK, MessageBoxImage.Error);
                    return;
                }

                bool result = _userService.ChangePassword(customer.UserId.Value, oldPassword, newPassword);

                if (result)
                {
                    MessageBox.Show("Đã thay đổi mật khẩu thành công!", 
                        "Thành công", MessageBoxButton.OK, MessageBoxImage.Information);
                    ResetForm();
                }
                else
                {
                    MessageBox.Show("Thay đổi mật khẩu thất bại! Vui lòng kiểm tra lại mật khẩu hiện tại.", 
                        "Lỗi", MessageBoxButton.OK, MessageBoxImage.Error);
                }
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Lỗi khi thay đổi mật khẩu: {ex.Message}", 
                    "Lỗi", MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void btnReset_Click(object sender, RoutedEventArgs e)
        {
            ResetForm();
        }

        private void ResetForm()
        {
            txtOldPassword.Password = string.Empty;
            txtNewPassword.Password = string.Empty;
            txtConfirmPassword.Password = string.Empty;
        }
    }
}

