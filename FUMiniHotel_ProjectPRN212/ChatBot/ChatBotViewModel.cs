using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Net.Http;
using System.Runtime.CompilerServices;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Input;
using FUMiniHotel_ProjectPRN212.Helpers;
using DataAccessLayer;
using BusinessObjects;
using System.Linq;

namespace FUMiniHotel_ProjectPRN212.ChatBot
{
    public class ChatBotViewModel : INotifyPropertyChanged
    {
        private string _currentMessage;
        private readonly Action _scrollAction;
        private readonly RoomDAO _roomDAO;
        private readonly BookingDAO _bookingDAO;
        private readonly ServiceDAO _serviceDAO;
        private readonly int _customerId;

        public ObservableCollection<ChatMessage> Messages { get; set; }
        public ICommand SendMessageCommand { get; set; }

        public string CurrentMessage
        {
            get => _currentMessage;
            set { _currentMessage = value; OnPropertyChanged(); }
        }

        public ChatBotViewModel(Action scrollAction, int customerId = 0)
        {
            Messages = new ObservableCollection<ChatMessage>();
            _scrollAction = scrollAction;
            _customerId = customerId;
            _roomDAO = new RoomDAO();
            _bookingDAO = new BookingDAO();
            _serviceDAO = new ServiceDAO();
            SendMessageCommand = new RelayCommand(async _ => await SendMessageAsync());
        }

        public async Task SendMessageAsync()
        {
            if (string.IsNullOrWhiteSpace(CurrentMessage))
                return;

            // Add user message
            Messages.Add(new ChatMessage
            {
                Message = CurrentMessage,
                IsUser = true
            });
            _scrollAction();

            string userInput = CurrentMessage;
            CurrentMessage = "";

            // Check if user is asking about services
            string serviceResult = TryProcessServiceQuery(userInput);
            if (!string.IsNullOrEmpty(serviceResult))
            {
                Messages.Add(new ChatMessage
                {
                    Message = serviceResult,
                    IsUser = false
                });
                _scrollAction();
                return;
            }

            // Check if user wants to book a room
            string bookingResult = await TryProcessBookingAsync(userInput);
            if (!string.IsNullOrEmpty(bookingResult))
            {
                Messages.Add(new ChatMessage
                {
                    Message = bookingResult,
                    IsUser = false
                });
                _scrollAction();
                return;
            }

            // 🔥 Call OpenAI API for general chat
            string aiResponse = await GetAIResponseAsync(userInput);

            Messages.Add(new ChatMessage
            {
                Message = aiResponse,
                IsUser = false
            });
            _scrollAction();
        }

        private async Task<string> TryProcessBookingAsync(string userMessage)
        {
            // Check if user wants to book (in Vietnamese or English)
            string lowerMessage = userMessage.ToLower();
            bool isBookingRequest = (lowerMessage.Contains("đặt phòng") || 
                                   lowerMessage.Contains("book") ||
                                   lowerMessage.Contains("reserve") ||
                                   (lowerMessage.Contains("đặt") && lowerMessage.Contains("phòng"))) &&
                                   _customerId > 0;

            if (!isBookingRequest)
                return string.Empty;

            try
            {
                // Check if user just wants to see available rooms (no specific dates/room mentioned)
                bool hasSpecificInfo = lowerMessage.Any(char.IsDigit) || 
                                      lowerMessage.Contains("ngày") ||
                                      lowerMessage.Contains("date") ||
                                      lowerMessage.Contains("từ") ||
                                      lowerMessage.Contains("đến") ||
                                      lowerMessage.Contains("from") ||
                                      lowerMessage.Contains("to");

                // If no specific info, show available rooms
                if (!hasSpecificInfo)
                {
                    return GetAvailableRoomsList();
                }

                // Use AI to extract booking information
                var bookingInfo = await ExtractBookingInfoAsync(userMessage);
                
                if (bookingInfo == null || bookingInfo.StartDate == DateTime.MinValue)
                {
                    return GetAvailableRoomsList() + 
                           "\n\n📝 Để đặt phòng, vui lòng cung cấp:\n" +
                           "- Số phòng (ví dụ: Phòng 101)\n" +
                           "- Ngày nhận phòng (ví dụ: 25/12/2024)\n" +
                           "- Ngày trả phòng (ví dụ: 27/12/2024)\n" +
                           "- Dịch vụ kèm theo (tùy chọn, ví dụ: Massage 2 lần)\n\n" +
                           "Ví dụ: 'Đặt phòng 101 từ 25/12/2024 đến 27/12/2024'\n" +
                           "Hoặc: 'Đặt phòng 101 từ 25/12/2024 đến 27/12/2024 và thêm dịch vụ Massage 2 lần'";
                }

                // Validate dates
                if (bookingInfo.StartDate >= bookingInfo.EndDate)
                {
                    return "Ngày trả phòng phải sau ngày nhận phòng. Vui lòng kiểm tra lại.\n\n" + GetAvailableRoomsList();
                }

                if (bookingInfo.StartDate < DateTime.Today)
                {
                    return "Ngày nhận phòng không thể là ngày trong quá khứ. Vui lòng chọn ngày từ hôm nay trở đi.\n\n" + GetAvailableRoomsList();
                }

                // Find room by number or get first available room
                BusinessObjects.Room selectedRoom = null;
                
                if (!string.IsNullOrEmpty(bookingInfo.RoomNumber))
                {
                    var allRooms = _roomDAO.GetAllRooms();
                    selectedRoom = allRooms.FirstOrDefault(r => 
                        r.RoomNumber.Equals(bookingInfo.RoomNumber, StringComparison.OrdinalIgnoreCase));
                    
                    if (selectedRoom == null)
                    {
                        return $"Không tìm thấy phòng {bookingInfo.RoomNumber}. Vui lòng kiểm tra lại số phòng.";
                    }
                }
                else if (bookingInfo.RoomTypeId.HasValue)
                {
                    // Get first available room of this type
                    var availableRooms = _roomDAO.GetAvailableRooms(
                        bookingInfo.StartDate, 
                        bookingInfo.EndDate, 
                        bookingInfo.RoomTypeId);
                    
                    if (!availableRooms.Any())
                    {
                        return $"Không còn phòng loại này trong khoảng thời gian từ {bookingInfo.StartDate:dd/MM/yyyy} đến {bookingInfo.EndDate:dd/MM/yyyy}.";
                    }
                    
                    selectedRoom = availableRooms.First();
                }
                else
                {
                    // Get first available room
                    var availableRooms = _roomDAO.GetAvailableRooms(
                        bookingInfo.StartDate, 
                        bookingInfo.EndDate);
                    
                    if (!availableRooms.Any())
                    {
                        return $"Không còn phòng trống trong khoảng thời gian từ {bookingInfo.StartDate:dd/MM/yyyy} đến {bookingInfo.EndDate:dd/MM/yyyy}.";
                    }
                    
                    selectedRoom = availableRooms.First();
                }

                // Check if room is available
                bool isAvailable = _bookingDAO.IsRoomAvailable(
                    selectedRoom.RoomId, 
                    bookingInfo.StartDate, 
                    bookingInfo.EndDate);

                if (!isAvailable)
                {
                    return $"Phòng {selectedRoom.RoomNumber} đã được đặt trong khoảng thời gian này. Vui lòng chọn phòng khác hoặc thay đổi ngày.";
                }

                // Process services
                var bookingServices = new List<BookingService>();
                var allServices = _serviceDAO.GetAllServices();
                var serviceDetails = new StringBuilder();
                var notFoundServices = new List<string>();

                foreach (var serviceInfo in bookingInfo.Services)
                {
                    BusinessObjects.Service service = null;
                    
                    // Try to find by ID first
                    if (serviceInfo.ServiceId > 0)
                    {
                        service = allServices.FirstOrDefault(s => s.ServiceId == serviceInfo.ServiceId);
                    }
                    
                    // If not found by ID, try to find by name
                    if (service == null && !string.IsNullOrEmpty(serviceInfo.ServiceName))
                    {
                        service = allServices.FirstOrDefault(s => 
                            s.ServiceName.Contains(serviceInfo.ServiceName, StringComparison.OrdinalIgnoreCase) ||
                            serviceInfo.ServiceName.Contains(s.ServiceName, StringComparison.OrdinalIgnoreCase));
                    }

                    if (service != null && serviceInfo.Quantity > 0)
                    {
                        bookingServices.Add(new BookingService
                        {
                            ServiceId = service.ServiceId,
                            Quantity = serviceInfo.Quantity,
                            TotalPrice = service.Price * serviceInfo.Quantity
                        });
                        
                        serviceDetails.AppendLine($"  • {service.ServiceName}: {serviceInfo.Quantity} lần x {service.Price:N0} VNĐ = {service.Price * serviceInfo.Quantity:N0} VNĐ");
                    }
                    else
                    {
                        // Track services that were not found
                        if (!string.IsNullOrEmpty(serviceInfo.ServiceName))
                        {
                            notFoundServices.Add(serviceInfo.ServiceName);
                        }
                    }
                }

                // Warn if some services were not found
                if (notFoundServices.Any())
                {
                    // Continue with booking but inform user about missing services
                    // This won't block the booking, just inform
                }

                // Calculate total price
                int days = (bookingInfo.EndDate - bookingInfo.StartDate).Days;
                if (days <= 0)
                {
                    throw new Exception("Số ngày đặt phòng phải lớn hơn 0");
                }
                
                decimal roomsTotal = selectedRoom.PricePerDay * days;
                decimal servicesTotal = bookingServices.Any() ? bookingServices.Sum(s => s.TotalPrice) : 0;
                decimal totalPrice = roomsTotal + servicesTotal;
                
                if (totalPrice <= 0)
                {
                    throw new Exception("Tổng tiền đặt phòng phải lớn hơn 0");
                }

                // Create booking
                var booking = new BusinessObjects.Booking
                {
                    CustomerId = _customerId,
                    BookingDate = DateTime.Now,
                    Status = "Confirmed",
                    TotalPrice = totalPrice
                };

                var roomBookings = new List<BookingDetail>
                {
                    new BookingDetail
                    {
                        RoomId = selectedRoom.RoomId,
                        StartDate = bookingInfo.StartDate,
                        EndDate = bookingInfo.EndDate,
                        ActualPrice = selectedRoom.PricePerDay
                    }
                };

                // Validate services before creating booking (only if there are services)
                if (bookingServices.Any())
                {
                    foreach (var bs in bookingServices)
                    {
                        if (bs.ServiceId <= 0)
                        {
                            throw new Exception($"Dịch vụ không hợp lệ: ServiceId = {bs.ServiceId}. Vui lòng kiểm tra lại tên dịch vụ.");
                        }
                        if (bs.Quantity <= 0)
                        {
                            throw new Exception($"Số lượng dịch vụ phải lớn hơn 0");
                        }
                        if (bs.TotalPrice <= 0)
                        {
                            throw new Exception($"Giá dịch vụ không hợp lệ. Vui lòng kiểm tra lại thông tin dịch vụ.");
                        }
                    }
                }

                // Only pass services if list is not empty
                List<BookingService> servicesToBook = bookingServices.Any() ? bookingServices : null;
                
                // Debug logging
                System.Diagnostics.Debug.WriteLine($"Creating booking - CustomerId: {_customerId}, Rooms: {roomBookings.Count}, Services: {servicesToBook?.Count ?? 0}, TotalPrice: {totalPrice}");

                var result = _bookingDAO.CreateBooking(booking, roomBookings, servicesToBook);

                var response = new StringBuilder();
                response.AppendLine("✅ Đặt phòng thành công!\n");
                response.AppendLine($"📋 Mã đặt phòng: {result.BookingId}");
                response.AppendLine($"🏨 Phòng: {selectedRoom.RoomNumber} ({selectedRoom.RoomType?.TypeName ?? "N/A"})");
                response.AppendLine($"📅 Từ: {bookingInfo.StartDate:dd/MM/yyyy}");
                response.AppendLine($"📅 Đến: {bookingInfo.EndDate:dd/MM/yyyy}");
                response.AppendLine($"💰 Tiền phòng: {roomsTotal:N0} VNĐ");
                
                if (bookingServices.Any())
                {
                    response.AppendLine($"\n🛎️ Dịch vụ đã đặt:");
                    response.Append(serviceDetails);
                    response.AppendLine($"💰 Tổng tiền dịch vụ: {servicesTotal:N0} VNĐ");
                }
                
                if (notFoundServices.Any())
                {
                    response.AppendLine($"\n⚠️ Lưu ý: Không tìm thấy các dịch vụ sau: {string.Join(", ", notFoundServices)}");
                    response.AppendLine("Vui lòng kiểm tra lại tên dịch vụ hoặc liên hệ bộ phận hỗ trợ để thêm dịch vụ sau.");
                }
                
                response.AppendLine($"\n💰 TỔNG CỘNG: {totalPrice:N0} VNĐ");
                response.AppendLine($"\nCảm ơn bạn đã đặt phòng tại FU Mini Hotel!");

                return response.ToString();
            }
            catch (Exception ex)
            {
                // Log full exception details for debugging
                System.Diagnostics.Debug.WriteLine($"Booking Error: {ex.Message}");
                System.Diagnostics.Debug.WriteLine($"Stack Trace: {ex.StackTrace}");
                if (ex.InnerException != null)
                {
                    System.Diagnostics.Debug.WriteLine($"Inner Exception: {ex.InnerException.Message}");
                }

                return $"❌ Lỗi khi đặt phòng: {ex.Message}\n\n" +
                       $"Chi tiết: {ex.GetType().Name}\n\n" +
                       $"Vui lòng thử lại hoặc liên hệ bộ phận hỗ trợ.\n\n" +
                       $"💡 Gợi ý: Kiểm tra lại thông tin phòng, ngày tháng và tên dịch vụ (nếu có).";
            }
        }

        private async Task<BookingInfo> ExtractBookingInfoAsync(string userMessage)
        {
            try
            {
                string apiKey = ConfigurationHelper.GetOpenAIApiKey();
                if (string.IsNullOrWhiteSpace(apiKey))
                    return null;

                using var client = new HttpClient();
                client.DefaultRequestHeaders.Add("Authorization", $"Bearer {apiKey}");

                // Get available rooms and services for context
                var allRooms = _roomDAO.GetAllRooms();
                var roomList = string.Join(", ", allRooms.Take(10).Select(r => $"Phòng {r.RoomNumber} (Loại: {r.RoomType?.TypeName ?? "N/A"})"));
                
                var allServices = _serviceDAO.GetAllServices();
                var serviceList = string.Join(", ", allServices.Select(s => $"{s.ServiceName} (ID: {s.ServiceId}, Giá: {s.Price:N0} VNĐ)"));

                var systemPrompt = @"You are a booking assistant. Extract booking information from user messages.
Return ONLY a JSON object with this exact format:
{
  ""roomNumber"": ""101"" or null if not specified,
  ""roomTypeId"": 1 or null if not specified,
  ""startDate"": ""2024-12-25"" (YYYY-MM-DD format) or null,
  ""endDate"": ""2024-12-27"" (YYYY-MM-DD format) or null,
  ""services"": [
    {""serviceId"": 1, ""serviceName"": ""Massage"", ""quantity"": 2},
    {""serviceId"": 2, ""serviceName"": ""Breakfast"", ""quantity"": 1}
  ] or empty array if no services mentioned
}
If date is not specified, use today as startDate and tomorrow as endDate.
If room is not specified, set both roomNumber and roomTypeId to null.
For services, extract service name and quantity from user message. Match service names from the available services list.
Return ONLY the JSON, no other text.";

                var requestBody = new
                {
                    model = "gpt-4o-mini",
                    messages = new[]
                    {
                        new { role = "system", content = systemPrompt },
                        new { role = "user", content = $"Available rooms: {roomList}\n\nAvailable services: {serviceList}\n\nUser message: {userMessage}" }
                    },
                    temperature = 0.3
                };

                string json = JsonSerializer.Serialize(requestBody);
                var content = new StringContent(json, Encoding.UTF8, "application/json");

                HttpResponseMessage response =
                    await client.PostAsync("https://api.openai.com/v1/chat/completions", content);

                string resultJson = await response.Content.ReadAsStringAsync();

                if (!response.IsSuccessStatusCode)
                    return null;

                using var doc = JsonDocument.Parse(resultJson);
                if (doc.RootElement.TryGetProperty("choices", out var choicesElement) &&
                    choicesElement.GetArrayLength() > 0)
                {
                    var firstChoice = choicesElement[0];
                    if (firstChoice.TryGetProperty("message", out var messageElement) &&
                        messageElement.TryGetProperty("content", out var contentElement))
                    {
                        string aiResponse = contentElement.GetString();
                        
                        // Extract JSON from response (might have markdown code blocks)
                        string jsonContent = aiResponse.Trim();
                        if (jsonContent.StartsWith("```json"))
                            jsonContent = jsonContent.Substring(7);
                        if (jsonContent.StartsWith("```"))
                            jsonContent = jsonContent.Substring(3);
                        if (jsonContent.EndsWith("```"))
                            jsonContent = jsonContent.Substring(0, jsonContent.Length - 3);
                        jsonContent = jsonContent.Trim();

                        using var bookingDoc = JsonDocument.Parse(jsonContent);
                        var root = bookingDoc.RootElement;

                        var bookingInfo = new BookingInfo();

                        if (root.TryGetProperty("roomNumber", out var roomNumberElement))
                        {
                            var roomNum = roomNumberElement.GetString();
                            if (!string.IsNullOrEmpty(roomNum) && roomNum != "null")
                                bookingInfo.RoomNumber = roomNum;
                        }

                        if (root.TryGetProperty("roomTypeId", out var roomTypeElement))
                        {
                            if (roomTypeElement.ValueKind != JsonValueKind.Null)
                                bookingInfo.RoomTypeId = roomTypeElement.GetInt32();
                        }

                        // Extract services
                        if (root.TryGetProperty("services", out var servicesElement) && 
                            servicesElement.ValueKind == JsonValueKind.Array)
                        {
                            foreach (var serviceElement in servicesElement.EnumerateArray())
                            {
                                var serviceInfo = new ServiceBookingInfo();
                                
                                if (serviceElement.TryGetProperty("serviceId", out var serviceIdElement))
                                {
                                    serviceInfo.ServiceId = serviceIdElement.GetInt32();
                                }
                                
                                if (serviceElement.TryGetProperty("serviceName", out var serviceNameElement))
                                {
                                    serviceInfo.ServiceName = serviceNameElement.GetString();
                                }
                                
                                if (serviceElement.TryGetProperty("quantity", out var quantityElement))
                                {
                                    serviceInfo.Quantity = quantityElement.GetInt32();
                                }
                                
                                if (serviceInfo.ServiceId > 0 && serviceInfo.Quantity > 0)
                                {
                                    bookingInfo.Services.Add(serviceInfo);
                                }
                            }
                        }

                        // Only set dates if they were actually provided in the message
                        bool hasDates = userMessage.ToLower().Any(c => char.IsDigit(c)) &&
                                       (userMessage.ToLower().Contains("ngày") ||
                                        userMessage.ToLower().Contains("date") ||
                                        userMessage.ToLower().Contains("từ") ||
                                        userMessage.ToLower().Contains("đến") ||
                                        userMessage.ToLower().Contains("from") ||
                                        userMessage.ToLower().Contains("to"));

                        if (hasDates)
                        {
                            DateTime startDate = DateTime.Today;
                            if (root.TryGetProperty("startDate", out var startDateElement))
                            {
                                var startDateStr = startDateElement.GetString();
                                if (!string.IsNullOrEmpty(startDateStr) && startDateStr != "null")
                                {
                                    if (DateTime.TryParse(startDateStr, out var parsedStart))
                                        startDate = parsedStart;
                                }
                            }
                            bookingInfo.StartDate = startDate;

                            DateTime endDate = DateTime.Today.AddDays(1);
                            if (root.TryGetProperty("endDate", out var endDateElement))
                            {
                                var endDateStr = endDateElement.GetString();
                                if (!string.IsNullOrEmpty(endDateStr) && endDateStr != "null")
                                {
                                    if (DateTime.TryParse(endDateStr, out var parsedEnd))
                                        endDate = parsedEnd;
                                }
                            }
                            bookingInfo.EndDate = endDate;
                        }
                        else
                        {
                            // No dates specified - set to MinValue to indicate missing
                            bookingInfo.StartDate = DateTime.MinValue;
                            bookingInfo.EndDate = DateTime.MinValue;
                        }

                        return bookingInfo;
                    }
                }

                return null;
            }
            catch
            {
                return null;
            }
        }

        private string TryProcessServiceQuery(string userMessage)
        {
            string lowerMessage = userMessage.ToLower();
            bool isServiceQuery = lowerMessage.Contains("dịch vụ") || 
                                 lowerMessage.Contains("service") ||
                                 lowerMessage.Contains("services") ||
                                 lowerMessage.Contains("có những dịch vụ") ||
                                 lowerMessage.Contains("danh sách dịch vụ") ||
                                 lowerMessage.Contains("list services");

            if (!isServiceQuery)
                return string.Empty;

            return GetAvailableServicesList();
        }

        private string GetAvailableServicesList()
        {
            try
            {
                var allServices = _serviceDAO.GetAllServices();

                var serviceInfo = new StringBuilder();
                serviceInfo.AppendLine("🛎️ **DANH SÁCH DỊCH VỤ KHÁCH SẠN**\n");

                if (allServices.Any())
                {
                    serviceInfo.AppendLine($"Hiện có {allServices.Count} dịch vụ:\n");
                    
                    foreach (var service in allServices)
                    {
                        serviceInfo.AppendLine($"• **{service.ServiceName}**");
                        serviceInfo.AppendLine($"  - Giá: {service.Price:N0} VNĐ");
                        if (!string.IsNullOrEmpty(service.Description))
                            serviceInfo.AppendLine($"  - Mô tả: {service.Description}");
                        serviceInfo.AppendLine();
                    }

                    serviceInfo.AppendLine("💡 Bạn có thể đặt dịch vụ cùng với phòng khi đặt phòng.");
                    serviceInfo.AppendLine("Ví dụ: 'Đặt phòng 101 từ 25/12/2024 đến 27/12/2024 và thêm dịch vụ Massage 2 lần'");
                }
                else
                {
                    serviceInfo.AppendLine("Hiện tại không có dịch vụ nào.");
                }

                return serviceInfo.ToString();
            }
            catch (Exception ex)
            {
                return $"Lỗi khi lấy danh sách dịch vụ: {ex.Message}";
            }
        }

        private class BookingInfo
        {
            public string RoomNumber { get; set; }
            public int? RoomTypeId { get; set; }
            public DateTime StartDate { get; set; }
            public DateTime EndDate { get; set; }
            public List<ServiceBookingInfo> Services { get; set; } = new List<ServiceBookingInfo>();
        }

        private class ServiceBookingInfo
        {
            public int ServiceId { get; set; }
            public string ServiceName { get; set; }
            public int Quantity { get; set; }
        }

        private async Task<string> GetAIResponseAsync(string userMessage)
        {
            try
            {
                // ✅ Read API key from appsettings.json
                string apiKey = ConfigurationHelper.GetOpenAIApiKey();
                if (string.IsNullOrWhiteSpace(apiKey))
                    return "Error: API key is missing.";

                // Check if user is asking about rooms
                string roomContext = GetRoomAvailabilityContext(userMessage);

                using var client = new HttpClient();
                client.DefaultRequestHeaders.Add("Authorization", $"Bearer {apiKey}");

                // Build system message with room and service information
                var systemMessage = @"You are a helpful assistant for FU Mini Hotel. You help customers with room bookings, service bookings, and hotel information. 
When customers ask about available rooms or booked rooms, provide accurate information based on the room data provided.
When customers ask about services, provide information about available services.
You can also help customers book rooms with services. When they want to book, guide them to provide: room number (or room type), check-in date, check-out date, and optionally services with quantities.
Example: 'Đặt phòng 101 từ 25/12/2024 đến 27/12/2024 và thêm dịch vụ Massage 2 lần' or 'Book room 101 from 25/12/2024 to 27/12/2024 with 2 Massage services'.
Respond in Vietnamese when the customer writes in Vietnamese, otherwise respond in English.";

                var messages = new List<object>
                {
                    new { role = "system", content = systemMessage }
                };

                // Get service context
                string serviceContext = GetServiceContext(userMessage);

                // Add room and service context if available
                string combinedContext = "";
                if (!string.IsNullOrEmpty(roomContext))
                {
                    combinedContext += $"Room Information:\n{roomContext}\n\n";
                }
                if (!string.IsNullOrEmpty(serviceContext))
                {
                    combinedContext += $"Service Information:\n{serviceContext}\n\n";
                }

                if (!string.IsNullOrEmpty(combinedContext))
                {
                    messages.Add(new { role = "user", content = $"{combinedContext}Customer Question: {userMessage}" });
                }
                else
                {
                    messages.Add(new { role = "user", content = userMessage });
                }

                var requestBody = new
                {
                    model = "gpt-4o-mini",
                    messages = messages
                };

                string json = JsonSerializer.Serialize(requestBody);
                var content = new StringContent(json, Encoding.UTF8, "application/json");

                HttpResponseMessage response =
                    await client.PostAsync("https://api.openai.com/v1/chat/completions", content);

                string resultJson = await response.Content.ReadAsStringAsync();

                using var doc = JsonDocument.Parse(resultJson);

                if (!response.IsSuccessStatusCode)
                {
                    if (doc.RootElement.TryGetProperty("error", out var errorElement) &&
                        errorElement.TryGetProperty("message", out var messageElement))
                    {
                        return $"OpenAI error: {messageElement.GetString()}";
                    }

                    return $"OpenAI error: HTTP {(int)response.StatusCode}";
                }

                if (doc.RootElement.TryGetProperty("choices", out var choicesElement) &&
                    choicesElement.GetArrayLength() > 0)
                {
                    var firstChoice = choicesElement[0];
                    if (firstChoice.TryGetProperty("message", out var messageElement) &&
                        messageElement.TryGetProperty("content", out var contentElement))
                    {
                        string aiReply = contentElement.GetString();
                        return aiReply ?? "No response from AI.";
                    }
                }

                return "OpenAI error: response payload missing chat content.";
            }
            catch (Exception ex)
            {
                return $"Error: {ex.Message}";
            }
        }

        private string GetAvailableRoomsList()
        {
            try
            {
                var allRooms = _roomDAO.GetAllRooms();
                var today = DateTime.Today;
                var nextWeek = today.AddDays(7);

                // Get available rooms for next week
                var availableRooms = _roomDAO.GetAvailableRooms(today, nextWeek);

                var roomInfo = new StringBuilder();
                roomInfo.AppendLine("🏨 **DANH SÁCH PHÒNG CÓ SẴN**\n");

                if (availableRooms.Any())
                {
                    roomInfo.AppendLine($"Hiện có {availableRooms.Count} phòng có sẵn:\n");
                    
                    foreach (var room in availableRooms.Take(15))
                    {
                        roomInfo.AppendLine($"• **Phòng {room.RoomNumber}**");
                        roomInfo.AppendLine($"  - Loại: {room.RoomType?.TypeName ?? "N/A"}");
                        roomInfo.AppendLine($"  - Giá: {room.PricePerDay:N0} VNĐ/ngày");
                        roomInfo.AppendLine($"  - Sức chứa: {room.MaxCapacity} người");
                        if (!string.IsNullOrEmpty(room.Description))
                            roomInfo.AppendLine($"  - Mô tả: {room.Description}");
                        roomInfo.AppendLine();
                    }

                    if (availableRooms.Count > 15)
                        roomInfo.AppendLine($"... và {availableRooms.Count - 15} phòng khác\n");

                    roomInfo.AppendLine("💡 Để đặt phòng, vui lòng cho tôi biết:");
                    roomInfo.AppendLine("   - Số phòng bạn muốn đặt");
                    roomInfo.AppendLine("   - Ngày nhận phòng (check-in)");
                    roomInfo.AppendLine("   - Ngày trả phòng (check-out)");
                    roomInfo.AppendLine("   - Dịch vụ kèm theo (tùy chọn)");
                    roomInfo.AppendLine("\nVí dụ: 'Đặt phòng 101 từ 25/12/2024 đến 27/12/2024'");
                    roomInfo.AppendLine("Hoặc: 'Đặt phòng 101 từ 25/12/2024 đến 27/12/2024 và thêm dịch vụ Massage 2 lần'");
                    roomInfo.AppendLine("\n💡 Để xem danh sách dịch vụ, hãy hỏi: 'Có những dịch vụ gì?' hoặc 'Danh sách dịch vụ'");
                }
                else
                {
                    roomInfo.AppendLine("Hiện tại không còn phòng trống trong tuần tới.");
                    roomInfo.AppendLine("Vui lòng thử lại với khoảng thời gian khác.");
                }

                return roomInfo.ToString();
            }
            catch (Exception ex)
            {
                return $"Lỗi khi lấy danh sách phòng: {ex.Message}";
            }
        }

        private string GetRoomAvailabilityContext(string userMessage)
        {
            // Check if user is asking about rooms (in Vietnamese or English)
            string lowerMessage = userMessage.ToLower();
            bool isRoomQuery = lowerMessage.Contains("phòng") || 
                              lowerMessage.Contains("room") ||
                              lowerMessage.Contains("đặt phòng") ||
                              lowerMessage.Contains("book") ||
                              lowerMessage.Contains("available") ||
                              lowerMessage.Contains("trống") ||
                              lowerMessage.Contains("có sẵn") ||
                              lowerMessage.Contains("đã đặt") ||
                              lowerMessage.Contains("booked");

            if (!isRoomQuery)
                return string.Empty;

            try
            {
                var allRooms = _roomDAO.GetAllRooms();
                var today = DateTime.Today;
                var nextMonth = today.AddMonths(1);

                // Get all rooms with their current status
                var roomInfo = new StringBuilder();
                roomInfo.AppendLine("=== THÔNG TIN PHÒNG KHÁCH SẠN ===");
                roomInfo.AppendLine();

                // Get booked rooms for today
                var bookedRoomIds = _bookingDAO.GetAllBookingsWithDetails()
                    .Where(b => b.Status != "Cancelled")
                    .SelectMany(b => b.BookingDetails)
                    .Where(bd => bd.StartDate <= today && bd.EndDate >= today)
                    .Select(bd => bd.RoomId)
                    .Distinct()
                    .ToList();

                // Get available rooms (not booked today)
                var availableRooms = allRooms
                    .Where(r => r.Status == "Available")
                    .Where(r => !bookedRoomIds.Contains(r.RoomId))
                    .ToList();

                var bookedRooms = allRooms
                    .Where(r => bookedRoomIds.Contains(r.RoomId))
                    .ToList();

                roomInfo.AppendLine($"TỔNG SỐ PHÒNG: {allRooms.Count}");
                roomInfo.AppendLine($"PHÒNG CÓ SẴN (hôm nay): {availableRooms.Count}");
                roomInfo.AppendLine($"PHÒNG ĐÃ ĐẶT (hôm nay): {bookedRooms.Count}");
                roomInfo.AppendLine();

                if (availableRooms.Any())
                {
                    roomInfo.AppendLine("--- PHÒNG CÓ SẴN ---");
                    foreach (var room in availableRooms.Take(20)) // Limit to 20 rooms
                    {
                        roomInfo.AppendLine($"• Phòng {room.RoomNumber} - {room.RoomType?.TypeName ?? "N/A"} - " +
                                          $"Giá: {room.PricePerDay:N0} VNĐ/ngày - " +
                                          $"Sức chứa: {room.MaxCapacity} người");
                        if (!string.IsNullOrEmpty(room.Description))
                            roomInfo.AppendLine($"  Mô tả: {room.Description}");
                    }
                    if (availableRooms.Count > 20)
                        roomInfo.AppendLine($"... và {availableRooms.Count - 20} phòng khác");
                    roomInfo.AppendLine();
                }

                if (bookedRooms.Any())
                {
                    roomInfo.AppendLine("--- PHÒNG ĐÃ ĐẶT (hôm nay) ---");
                    var bookingDetails = _bookingDAO.GetAllBookingsWithDetails()
                        .Where(b => b.Status != "Cancelled")
                        .SelectMany(b => b.BookingDetails)
                        .Where(bd => bd.StartDate <= today && bd.EndDate >= today)
                        .ToList();

                    foreach (var detail in bookingDetails.Take(15))
                    {
                        var room = detail.Room;
                        if (room != null)
                        {
                            roomInfo.AppendLine($"• Phòng {room.RoomNumber} - " +
                                              $"Từ {detail.StartDate:dd/MM/yyyy} đến {detail.EndDate:dd/MM/yyyy}");
                        }
                    }
                    if (bookingDetails.Count > 15)
                        roomInfo.AppendLine($"... và {bookingDetails.Count - 15} đặt phòng khác");
                }

                return roomInfo.ToString();
            }
            catch (Exception ex)
            {
                return $"Lỗi khi lấy thông tin phòng: {ex.Message}";
            }
        }

        private string GetServiceContext(string userMessage)
        {
            // Check if user is asking about services (in Vietnamese or English)
            string lowerMessage = userMessage.ToLower();
            bool isServiceQuery = lowerMessage.Contains("dịch vụ") || 
                                 lowerMessage.Contains("service") ||
                                 lowerMessage.Contains("services") ||
                                 lowerMessage.Contains("massage") ||
                                 lowerMessage.Contains("breakfast") ||
                                 lowerMessage.Contains("laundry") ||
                                 lowerMessage.Contains("spa");

            if (!isServiceQuery)
                return string.Empty;

            try
            {
                var allServices = _serviceDAO.GetAllServices();
                var serviceInfo = new StringBuilder();
                serviceInfo.AppendLine("=== THÔNG TIN DỊCH VỤ KHÁCH SẠN ===");
                serviceInfo.AppendLine();

                if (allServices.Any())
                {
                    serviceInfo.AppendLine($"TỔNG SỐ DỊCH VỤ: {allServices.Count}");
                    serviceInfo.AppendLine();
                    serviceInfo.AppendLine("--- DANH SÁCH DỊCH VỤ ---");
                    
                    foreach (var service in allServices)
                    {
                        serviceInfo.AppendLine($"• {service.ServiceName} - Giá: {service.Price:N0} VNĐ");
                        if (!string.IsNullOrEmpty(service.Description))
                            serviceInfo.AppendLine($"  Mô tả: {service.Description}");
                    }
                }
                else
                {
                    serviceInfo.AppendLine("Hiện tại không có dịch vụ nào.");
                }

                return serviceInfo.ToString();
            }
            catch (Exception ex)
            {
                return $"Lỗi khi lấy thông tin dịch vụ: {ex.Message}";
            }
        }

        public event PropertyChangedEventHandler PropertyChanged;
        private void OnPropertyChanged([CallerMemberName] string prop = "") =>
            PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(prop));
    }
}
