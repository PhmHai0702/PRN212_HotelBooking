using BusinessObjects;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DataAccessLayer
{
    public class BookingDAO
    {
        private readonly FuminiHotelProjectPrn212Context _context = new();


        public List<BookingService> GetBookingServices(int bookingId)
        {

                return _context.BookingServices
                    .Include(bs => bs.Service)
                    .Where(bs => bs.BookingId == bookingId)
                    .ToList();

        }
        public List<BookingDetail> GetBookingDetails(int bookingId)
        {

                return _context.BookingDetails
                    .Include(bd => bd.Room)
                    .ThenInclude(r => r.RoomType)
                    .Where(bd => bd.BookingId == bookingId)
                    .ToList();
            
        }
        public List<Booking> GetAllBookings()
        {
            return _context.Bookings
                .Include(b => b.Customer)
                .Include(b => b.BookingDetails)
                .OrderByDescending(b => b.BookingDate)
                .ToList();
        }
        public List<Booking> GetAllBookingsWithDetails()
        {
            return _context.Bookings
                .Include(b => b.Customer)
                .Include(b => b.BookingDetails)
                    .ThenInclude(bd => bd.Room)
                        .ThenInclude(r => r.RoomType)
                .OrderByDescending(b => b.BookingDate)
                .ToList();
        }
        public bool IsRoomAvailable(int roomId, DateTime startDate, DateTime endDate)
        {
            using (var context = new FuminiHotelProjectPrn212Context())
            {
                return !context.BookingDetails.Any(bd =>
                    bd.RoomId == roomId &&
                    !(endDate <= bd.StartDate || startDate >= bd.EndDate));
            }
        }

        // Get available rooms by date range and type
        public List<Room> GetAvailableRooms(DateTime startDate, DateTime endDate, int? roomTypeId = null)
        {
            using (var context = new FuminiHotelProjectPrn212Context())
            {
                var query = context.Rooms
                    .Include(r => r.RoomType)
                    .Where(r => r.Status == "Available");

                if (roomTypeId.HasValue)
                {
                    query = query.Where(r => r.RoomTypeId == roomTypeId);
                }

                var bookedRoomIds = context.BookingDetails
                    .Where(bd => !(endDate <= bd.StartDate || startDate >= bd.EndDate))
                    .Select(bd => bd.RoomId)
                    .Distinct();

                return query.Where(r => !bookedRoomIds.Contains(r.RoomId)).ToList();
            }
        }

        // Create new booking
        public Booking CreateBooking(Booking booking, List<BookingDetail> roomBookings, List<BookingService> bookingServices)
        {
            // Validate input
            if (booking == null) throw new ArgumentNullException(nameof(booking));
            if (roomBookings == null || !roomBookings.Any())
                throw new ArgumentException("Ít nhất một phòng phải được chọn");

            using (var context = new FuminiHotelProjectPrn212Context())
            {
                using (var transaction = context.Database.BeginTransaction())
                {
                    try
                    {
                        // 1. Kiểm tra phòng trống
                        foreach (var room in roomBookings)
                        {
                            if (context.BookingDetails.Any(b =>
                                b.RoomId == room.RoomId &&
                                b.StartDate < room.EndDate &&
                                b.EndDate > room.StartDate))
                            {
                                throw new Exception($"Phòng {room.RoomId} đã được đặt trong khoảng thời gian này");
                            }
                        }

                        // 2. Tính tổng tiền cho booking
                        decimal roomsTotal = roomBookings.Sum(r => 
                            r.ActualPrice * (decimal)(r.EndDate - r.StartDate).TotalDays);
                        
                        decimal servicesTotal = 0;
                        if (bookingServices != null && bookingServices.Any())
                        {
                            servicesTotal = bookingServices.Sum(s => s.TotalPrice);
                        }
                        
                        booking.TotalPrice = roomsTotal + servicesTotal;

                        // 3. Thêm booking trước để nhận BookingId
                        context.Bookings.Add(booking);
                        context.SaveChanges(); // Lúc này booking.BookingId đã được sinh tự động

                        // 4. Thêm room bookings và cập nhật status phòng
                        foreach (var room in roomBookings)
                        {
                            room.BookingId = booking.BookingId; // Sử dụng BookingId vừa sinh
                            context.BookingDetails.Add(room);
                            
                            // Cập nhật status phòng thành "Booked"
                            var roomEntity = context.Rooms.Find(room.RoomId);
                            if (roomEntity != null)
                            {
                                roomEntity.Status = "Booked";
                            }
                        }

                        // 5. Thêm services (nếu có) - chỉ set ServiceId, không set navigation property
                        if (bookingServices != null && bookingServices.Any())
                        {
                            foreach (var service in bookingServices)
                            {
                                // Validate Quantity
                                if (service.Quantity <= 0)
                                {
                                    throw new Exception($"Số lượng dịch vụ phải lớn hơn 0");
                                }
                                
                                var bookingService = new BookingService
                                {
                                    BookingId = booking.BookingId,
                                    ServiceId = service.ServiceId,
                                    Quantity = service.Quantity,
                                    TotalPrice = service.TotalPrice
                                };
                                context.BookingServices.Add(bookingService);
                            }
                        }

                        context.SaveChanges();
                        transaction.Commit();
                        return booking;
                    }
                    catch (DbUpdateException dbEx)
                    {
                        transaction.Rollback();
                        string errorMessage = dbEx.Message;
                        if (dbEx.InnerException != null)
                        {
                            errorMessage += "\n\nChi tiết: " + dbEx.InnerException.Message;
                        }
                        Console.WriteLine($"DB Error: {errorMessage}\n{dbEx.StackTrace}");
                        throw new Exception("Lỗi khi đặt phòng: " + errorMessage);
                    }
                    catch (Exception ex)
                    {
                        transaction.Rollback();
                        // Log error chi tiết hơn
                        string errorMessage = ex.Message;
                        if (ex.InnerException != null)
                        {
                            errorMessage += "\n\nChi tiết: " + ex.InnerException.Message;
                        }
                        Console.WriteLine($"Error: {errorMessage}\n{ex.StackTrace}");
                        throw new Exception("Lỗi khi đặt phòng: " + errorMessage);
                    }
                }
            }
        }

        // Get customer bookings
        public List<Booking> GetCustomerBookings(int customerId)
        {
            using (var context = new FuminiHotelProjectPrn212Context())
            {
                return context.Bookings
                    .Include(b => b.BookingDetails)
                        .ThenInclude(bd => bd.Room)
                        .ThenInclude(r => r.RoomType)
                    .Include(b => b.BookingServices)
                        .ThenInclude(bs => bs.Service)
                    .Where(b => b.CustomerId == customerId)
                    .OrderByDescending(b => b.BookingDate)
                    .ToList();
            }
        }

        // Cancel a room booking (cancels the room and all services)
        public bool CancelRoom(int bookingDetailId)
        {
            using (var context = new FuminiHotelProjectPrn212Context())
            {
                using (var transaction = context.Database.BeginTransaction())
                {
                    try
                    {
                        // Get the booking detail with room info
                        var bookingDetail = context.BookingDetails
                            .Include(bd => bd.Room)
                            .Include(bd => bd.Booking)
                            .FirstOrDefault(bd => bd.BookingDetailId == bookingDetailId);

                        if (bookingDetail == null)
                        {
                            throw new Exception("Không tìm thấy chi tiết đặt phòng.");
                        }

                        int bookingId = bookingDetail.BookingId ?? 0;
                        int? roomId = bookingDetail.RoomId;

                        // Get the booking with all details
                        var booking = context.Bookings
                            .Include(b => b.BookingDetails)
                            .Include(b => b.BookingServices)
                            .FirstOrDefault(b => b.BookingId == bookingId);

                        if (booking == null)
                        {
                            throw new Exception("Không tìm thấy đặt phòng.");
                        }

                        // Calculate the price of the room being cancelled
                        decimal cancelledRoomPrice = bookingDetail.ActualPrice * 
                            (decimal)(bookingDetail.EndDate - bookingDetail.StartDate).TotalDays;

                        // Remove the booking detail
                        context.BookingDetails.Remove(bookingDetail);

                        // Update room status to Available
                        if (roomId.HasValue)
                        {
                            var room = context.Rooms.Find(roomId.Value);
                            if (room != null)
                            {
                                room.Status = "Available";
                            }
                        }

                        // Remove all services associated with this booking
                        var services = context.BookingServices
                            .Where(bs => bs.BookingId == bookingId)
                            .ToList();
                        
                        decimal cancelledServicesPrice = services.Sum(s => s.TotalPrice);
                        context.BookingServices.RemoveRange(services);

                        // Save changes to remove booking detail and services
                        context.SaveChanges();

                        // Recalculate total price (remaining rooms only)
                        // Reload booking details after removal
                        var remainingBookingDetails = context.BookingDetails
                            .Where(bd => bd.BookingId == bookingId)
                            .ToList();
                        
                        decimal remainingRoomsTotal = remainingBookingDetails
                            .Sum(bd => bd.ActualPrice * (decimal)(bd.EndDate - bd.StartDate).TotalDays);

                        booking.TotalPrice = remainingRoomsTotal;
                        booking.Status = remainingBookingDetails.Count == 0 
                            ? "Cancelled" 
                            : booking.Status;

                        context.SaveChanges();

                        // Update invoice if exists
                        var invoice = context.Invoices
                            .FirstOrDefault(i => i.BookingId == bookingId);
                        
                        if (invoice != null)
                        {
                            invoice.TotalAmount = booking.TotalPrice;
                            if (booking.TotalPrice == 0)
                            {
                                invoice.PaymentStatus = "Refunded";
                            }
                            context.SaveChanges();
                        }

                        transaction.Commit();
                        return true;
                    }
                    catch (Exception ex)
                    {
                        transaction.Rollback();
                        throw new Exception("Lỗi khi hủy phòng: " + ex.Message);
                    }
                }
            }
        }

        // Cancel a service booking (keeps the room)
        public bool CancelService(int bookingServiceId)
        {
            using (var context = new FuminiHotelProjectPrn212Context())
            {
                using (var transaction = context.Database.BeginTransaction())
                {
                    try
                    {
                        // Get the booking service
                        var bookingService = context.BookingServices
                            .Include(bs => bs.Booking)
                            .FirstOrDefault(bs => bs.BookingServiceId == bookingServiceId);

                        if (bookingService == null)
                        {
                            throw new Exception("Không tìm thấy dịch vụ đã đặt.");
                        }

                        int bookingId = bookingService.BookingId ?? 0;
                        decimal cancelledServicePrice = bookingService.TotalPrice;

                        // Remove the booking service
                        context.BookingServices.Remove(bookingService);
                        context.SaveChanges(); // Save to update the collection

                        // Get the booking to recalculate total
                        var booking = context.Bookings
                            .Include(b => b.BookingDetails)
                            .Include(b => b.BookingServices)
                            .FirstOrDefault(b => b.BookingId == bookingId);

                        if (booking == null)
                        {
                            throw new Exception("Không tìm thấy đặt phòng.");
                        }

                        // Recalculate total price
                        decimal roomsTotal = booking.BookingDetails
                            .Sum(bd => bd.ActualPrice * (decimal)(bd.EndDate - bd.StartDate).TotalDays);
                        
                        decimal remainingServicesTotal = booking.BookingServices
                            .Sum(bs => bs.TotalPrice);

                        booking.TotalPrice = roomsTotal + remainingServicesTotal;
                        context.SaveChanges();

                        // Update invoice if exists
                        var invoice = context.Invoices
                            .FirstOrDefault(i => i.BookingId == bookingId);
                        
                        if (invoice != null)
                        {
                            invoice.TotalAmount = booking.TotalPrice;
                            context.SaveChanges();
                        }

                        transaction.Commit();
                        return true;
                    }
                    catch (Exception ex)
                    {
                        transaction.Rollback();
                        throw new Exception("Lỗi khi hủy dịch vụ: " + ex.Message);
                    }
                }
            }
        }

        // Add service to existing booking
        public bool AddServiceToBooking(int bookingId, int serviceId, int quantity)
        {
            using (var context = new FuminiHotelProjectPrn212Context())
            {
                using (var transaction = context.Database.BeginTransaction())
                {
                    try
                    {
                        // Get booking
                        var booking = context.Bookings
                            .Include(b => b.BookingServices)
                            .FirstOrDefault(b => b.BookingId == bookingId);

                        if (booking == null)
                        {
                            throw new Exception("Không tìm thấy đặt phòng.");
                        }

                        // Get service
                        var service = context.Services.Find(serviceId);
                        if (service == null)
                        {
                            throw new Exception("Không tìm thấy dịch vụ.");
                        }

                        if (quantity <= 0)
                        {
                            throw new Exception("Số lượng dịch vụ phải lớn hơn 0.");
                        }

                        // Check if service already exists in booking
                        var existingService = context.BookingServices
                            .FirstOrDefault(bs => bs.BookingId == bookingId && bs.ServiceId == serviceId);

                        if (existingService != null)
                        {
                            // Update quantity if service already exists
                            existingService.Quantity += quantity;
                            existingService.TotalPrice = service.Price * existingService.Quantity;
                        }
                        else
                        {
                            // Add new service
                            var bookingService = new BookingService
                            {
                                BookingId = bookingId,
                                ServiceId = serviceId,
                                Quantity = quantity,
                                TotalPrice = service.Price * quantity
                            };
                            context.BookingServices.Add(bookingService);
                        }

                        // Recalculate total price
                        // Load booking details to client first to calculate TotalDays
                        var bookingDetails = context.BookingDetails
                            .Where(bd => bd.BookingId == bookingId)
                            .ToList();
                        
                        decimal roomsTotal = bookingDetails
                            .Sum(bd => bd.ActualPrice * (decimal)(bd.EndDate - bd.StartDate).TotalDays);

                        decimal servicesTotal = context.BookingServices
                            .Where(bs => bs.BookingId == bookingId)
                            .Sum(bs => bs.TotalPrice);

                        booking.TotalPrice = roomsTotal + servicesTotal;
                        context.SaveChanges();

                        // Update invoice if exists
                        var invoice = context.Invoices
                            .FirstOrDefault(i => i.BookingId == bookingId);

                        if (invoice != null)
                        {
                            invoice.TotalAmount = booking.TotalPrice;
                            context.SaveChanges();
                        }

                        transaction.Commit();
                        return true;
                    }
                    catch (Exception ex)
                    {
                        transaction.Rollback();
                        throw new Exception("Lỗi khi thêm dịch vụ: " + ex.Message);
                    }
                }
            }
        }

        // Update service quantity in booking
        public bool UpdateServiceQuantity(int bookingServiceId, int newQuantity)
        {
            using (var context = new FuminiHotelProjectPrn212Context())
            {
                using (var transaction = context.Database.BeginTransaction())
                {
                    try
                    {
                        var bookingService = context.BookingServices
                            .Include(bs => bs.Service)
                            .Include(bs => bs.Booking)
                            .FirstOrDefault(bs => bs.BookingServiceId == bookingServiceId);

                        if (bookingService == null)
                        {
                            throw new Exception("Không tìm thấy dịch vụ đã đặt.");
                        }

                        if (newQuantity <= 0)
                        {
                            throw new Exception("Số lượng dịch vụ phải lớn hơn 0.");
                        }

                        int bookingId = bookingService.BookingId ?? 0;

                        // Update quantity and total price
                        bookingService.Quantity = newQuantity;
                        bookingService.TotalPrice = bookingService.Service.Price * newQuantity;
                        context.SaveChanges();

                        // Recalculate booking total
                        var booking = context.Bookings
                            .Include(b => b.BookingDetails)
                            .Include(b => b.BookingServices)
                            .FirstOrDefault(b => b.BookingId == bookingId);

                        if (booking != null)
                        {
                            // Calculate rooms total - already loaded in memory, so TotalDays can be calculated
                            decimal roomsTotal = booking.BookingDetails
                                .Sum(bd => bd.ActualPrice * (decimal)(bd.EndDate - bd.StartDate).TotalDays);

                            decimal servicesTotal = booking.BookingServices
                                .Sum(bs => bs.TotalPrice);

                            booking.TotalPrice = roomsTotal + servicesTotal;
                            context.SaveChanges();

                            // Update invoice if exists
                            var invoice = context.Invoices
                                .FirstOrDefault(i => i.BookingId == bookingId);

                            if (invoice != null)
                            {
                                invoice.TotalAmount = booking.TotalPrice;
                                context.SaveChanges();
                            }
                        }

                        transaction.Commit();
                        return true;
                    }
                    catch (Exception ex)
                    {
                        transaction.Rollback();
                        throw new Exception("Lỗi khi cập nhật dịch vụ: " + ex.Message);
                    }
                }
            }
        }
    }
}
