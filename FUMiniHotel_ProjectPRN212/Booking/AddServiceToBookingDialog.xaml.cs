using BusinessObjects;
using DataAccessLayer;
using System;
using System.Linq;
using System.Windows;

namespace FUMiniHotel_ProjectPRN212.Booking
{
    public partial class AddServiceToBookingDialog : Window
    {
        private readonly ServiceDAO _serviceDAO = new ServiceDAO();
        private BusinessObjects.Service _selectedService;
        private int _currentQuantity = 1;
        private int? _existingBookingServiceId; // For editing existing service
        private bool _isInitialized = false; // Flag to prevent early calls

        public int ServiceId { get; private set; }
        public int Quantity { get; private set; }
        public decimal TotalPrice { get; private set; }
        public bool IsEditMode { get; private set; }

        public AddServiceToBookingDialog(int? existingBookingServiceId = null, int? existingServiceId = null, int? existingQuantity = null)
        {
            InitializeComponent();
            _isInitialized = true; // Mark as initialized after InitializeComponent
            
            _existingBookingServiceId = existingBookingServiceId;
            IsEditMode = existingBookingServiceId.HasValue;

            if (IsEditMode)
            {
                txtTitle.Text = "CHỈNH SỬA DỊCH VỤ";
                btnSave.Content = "Cập nhật";
            }

            LoadServices();
            
            // If editing, pre-select the service and set quantity
            if (existingServiceId.HasValue && existingQuantity.HasValue)
            {
                _currentQuantity = existingQuantity.Value;
                txtQuantity.Text = existingQuantity.Value.ToString();
                
                // Select the service in grid
                var service = _serviceDAO.GetAllServices().FirstOrDefault(s => s.ServiceId == existingServiceId.Value);
                if (service != null)
                {
                    dgServices.SelectedItem = service;
                    _selectedService = service;
                    UpdateTotalPrice();
                }
            }
        }

        private void LoadServices()
        {
            try
            {
                var services = _serviceDAO.GetAllServices();
                dgServices.ItemsSource = services;
            }
            catch (Exception ex)
            {
                MessageBox.Show($"Lỗi khi tải danh sách dịch vụ: {ex.Message}", "Lỗi", 
                    MessageBoxButton.OK, MessageBoxImage.Error);
            }
        }

        private void TxtQuantity_TextChanged(object sender, System.Windows.Controls.TextChangedEventArgs e)
        {
            // Only process if window is fully initialized
            if (!_isInitialized || txtQuantity == null)
                return;

            if (int.TryParse(txtQuantity.Text, out int quantity) && quantity > 0)
            {
                _currentQuantity = quantity;
                UpdateTotalPrice();
            }
        }

        private void UpdateTotalPrice()
        {
            // Check if controls are initialized
            if (txtTotalPrice == null)
                return;

            if (_selectedService != null && _currentQuantity > 0)
            {
                decimal total = _selectedService.Price * _currentQuantity;
                txtTotalPrice.Text = $"Thành tiền: {total:N0} VND";
            }
            else
            {
                txtTotalPrice.Text = "Thành tiền: 0 VND";
            }
        }

        private void dgServices_SelectionChanged(object sender, System.Windows.Controls.SelectionChangedEventArgs e)
        {
            // Only process if window is fully initialized
            if (!_isInitialized || dgServices == null)
                return;

            if (dgServices.SelectedItem != null)
            {
                _selectedService = dgServices.SelectedItem as BusinessObjects.Service;
                UpdateTotalPrice();
            }
        }

        private void BtnSave_Click(object sender, RoutedEventArgs e)
        {
            if (_selectedService == null)
            {
                MessageBox.Show("Vui lòng chọn dịch vụ!", "Lỗi", 
                    MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            if (!int.TryParse(txtQuantity.Text, out int quantity) || quantity <= 0)
            {
                MessageBox.Show("Số lượng phải là số nguyên dương!", "Lỗi", 
                    MessageBoxButton.OK, MessageBoxImage.Error);
                return;
            }

            ServiceId = _selectedService.ServiceId;
            Quantity = quantity;
            TotalPrice = _selectedService.Price * quantity;

            DialogResult = true;
            Close();
        }

        private void BtnCancel_Click(object sender, RoutedEventArgs e)
        {
            DialogResult = false;
            Close();
        }
    }
}

