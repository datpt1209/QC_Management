# QC_Management
### Xác nhận LOT QC định lượng và thiết lập giới hạn kiểm soát

1. Sao lưu CSDL và chạy `Database/LotVerification.sql` một lần trên CSDL QC thử nghiệm. Script chỉ tạo bảng lưu hồ sơ và chỉ mục; không sửa range, kết quả hoặc trạng thái LOT đã có.
2. Vào **Thông tin QC**, chọn LOT rồi chọn đúng range thiết bị–xét nghiệm–level định lượng, bấm **Xác nhận LOT**.
3. Tab **Dữ liệu thực nghiệm**: nhập ngày/giá trị hoặc lấy IQC đúng ID range; không nhập trùng ID. Ghi lý do với điểm loại trừ, không tự loại chỉ vì vượt ngưỡng.
4. Tab **Thiết lập giới hạn và duyệt**: ghi phương pháp xét nghiệm, nguồn và giới hạn NSX (nhập nguyên IFU nếu có, không suy từ ±2SD), tiêu chí theo SOP khoa, Mean/SD đề xuất và căn cứ. CV tối đa là tùy chọn nếu SOP có quy định. Mean/SD thực nghiệm tính bằng SD mẫu (n−1); Range minh họa của PXN = Mean ± 2SD, khoảng Range = 4SD. Đây không phải quy tắc tự loại kết quả IQC.
5. Có thể dùng Mean/SD thực nghiệm, Mean mới + CV dài hạn (SD = |Mean| × CV/100), SD lịch sử, NSX/peer hoặc cách khác có giải trình. CV/SD lịch sử nhập từ nguồn đã được đánh giá phù hợp; không tự động gộp các LOT khác nồng độ.
6. Lưu nháp → gửi duyệt. Quản lý/Admin có thể phê duyệt hoặc yêu cầu sửa. Phê duyệt không tự đổi range. Chỉ thao tác **Áp dụng range đã duyệt** với xác nhận mới cập nhật Mean/SD PXN và Mean/SD đang dùng cho đúng range; không hồi cứu lại IQC cũ, không kích hoạt LOT, không đổi các kết quả bệnh nhân. Thông tin range thay đổi từ lúc lập hoặc LOT hết hạn sẽ chặn áp dụng. Từng bước lưu ảnh chụp dữ liệu và tác nhân, thời gian; bản lịch sử chỉ đọc.
7. Bấm **In hồ sơ** để in phiên bản đã lưu gồm 3 nhóm thông số, dữ liệu gốc, căn cứ và lịch sử. **In tổng hợp LOT** tạo hai bảng theo LOT và thiết bị đang chọn, chỉ bao gồm các range có hồ sơ đã duyệt/áp dụng mới nhất. Kiểm thử trên CSDL thử nghiệm trước khi dùng trong công việc thường quy.

Tham khảo: CLSI C24 (https://clsi.org/shop/standards/c24/); LABAC–SFBC 2026 (https://pubmed.ncbi.nlm.nih.gov/42720989/); Ellis et al., 2020 (https://pubmed.ncbi.nlm.nih.gov/32883061/); AACB consensus 2015 (https://pmc.ncbi.nlm.nih.gov/articles/PMC4745611/).
