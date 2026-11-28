# G54 Queue

Kiosk, bảng sảnh và đánh giá tại quầy của một chi nhánh ngân hàng. Nhân viên dùng mục **Quầy giao dịch**, trưởng phòng và quản lý chi nhánh dùng **Điều phối sảnh** trong BPMS.

## Chạy demo

Từ thư mục G54-Queue trong PowerShell, chạy `. .\setup.ps1` để tạo khóa cục bộ rồi `docker compose up --build -d`. Trong cùng phiên PowerShell chạy `..\Fall26_SEP490_G54\run.ps1` để BPMS kế thừa cấu hình. Nếu API BPMS đang dùng cấu hình cũ, khởi động lại API trong phiên này. DbMigrator BPMS phải chạy để cấp các quyền mới.

- Kiosk ở http://localhost:5480 và bảng gọi số ở /board. Dịch vụ khả dụng khi có nhân viên mở quầy tương ứng.
- Màn hình đánh giá ở /rating/1 đến /rating/4. Trên thiết bị của quầy, mở đường dẫn với phần fragment là giá trị DEVICE_n riêng của quầy. Trình duyệt lưu khóa trong phiên thiết bị và xóa fragment khỏi địa chỉ. Phiếu đánh giá hết hạn sau 2 phút.
- Quầy 1 và 3 dành cho Teller, 2 và 4 cho Sales. Quầy phụ 3 và 4 ban đầu tạm khóa. Quản lý chọn nhân viên, bật nghiệp vụ và bỏ khóa tại trang Điều phối sảnh. Ngưỡng chờ và tại quầy mặc định là 15/20 phút, cấu hình qua Queue__WaitLimitMinutes và Queue__ServiceLimitMinutes trên BPMS.
- Demo seed có 8 khách. SĐT từ 0000000001 đến 0000000008, CCCD từ 000000000001 đến 000000000008, cùng hai số cuối là cùng khách. Bốn khách đầu hạng thường, bốn khách sau ưu tiên. Mỗi khách có tên và mã CIF (CIF0000001 đến CIF0000008); khi khách lấy số bằng SĐT hoặc CCCD đã có, Work tạo từ lượt đó tự điền tên khách và CIF. Khách vãng lai không khớp hồ sơ thì Work để trống hai trường này. Seed yêu cầu Development và lệnh --migrate --seed-demo.
- Queue lưu sự kiện cùng giao dịch và BPMS đồng bộ mỗi 3 giây. Work và các dòng nhật ký dùng UUID để chống ghi lặp. Tư vấn thuần túy vẫn có lượt đánh giá. Endpoint BPMS GET /queue-counters/ratings.xlsx dành cho người có quyền quản lý import đánh giá, xuất các lượt có mã giao dịch duy nhất được đối chiếu với nhân viên.
- Ngoài demo, dùng HTTPS, lưu khóa trong kho bí mật, giới hạn /internal cho BPMS, dùng PostgreSQL riêng và chạy lệnh migration không có --seed-demo. Giao diện dùng tiếng Việt hoặc tiếng Anh.
