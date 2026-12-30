# QC_Management
### Hồ sơ hiệu chỉnh giới hạn kiểm soát theo nhóm (phiên bản hiện tại)

- Chạy thêm `Database/LotVerificationBatch.sql` trên CSDL kiểm tra đã sao lưu. Script mới chỉ tạo bảng hồ sơ nhóm và danh mục phương pháp, không sửa hoặc xóa bảng hồ sơ cũ.
- Vào **Thông tin QC → Hiệu chỉnh range**; chọn thiết bị, tạo một hồ sơ theo đợt; chọn nhiều LOT, level và xét nghiệm. **Danh mục phương pháp XN** khai báo phương pháp một lần theo cặp thiết bị–xét nghiệm, dùng lại cho các level/LOT.
- Tab **Thống kê thực nghiệm** lấy kết quả IQC hàng loạt, đúng từng ID range và không nhập trùng. Chọn dòng mở chi tiết để nhập/dán dữ liệu, nhập nguồn NSX, CV/SD lịch sử, căn cứ riêng hoặc lý do không đề nghị.
- Tab **Giới hạn đề xuất** chọn phương án SD từ combobox, có thể gán chung và điều chỉnh riêng từng dòng. Tính Mean/SD đề xuất từ thực nghiệm, SD/CV dài hạn hoặc nhập theo NSX/peer và giải trình. Dòng đủ tiêu chí số học và có Mean/SD khớp phương án có thể đánh dấu hàng loạt để đề nghị; đây không phải phê duyệt tự động. Khi đổi phương án hoặc tham số tính toán, đề xuất cũ bị xóa và phải tính lại. Nếu lựa chọn/làm tròn khác công thức, dùng phương án Khác (giải trình) và lưu căn cứ.
- Nhập SOP, n/ngày tối thiểu, nguồn, căn cứ và kết luận chung một lần. CV tối đa tùy SOP; tiêu chí riêng theo xét nghiệm có thể ghi ở chi tiết dòng. Lưu nháp → gửi duyệt theo cả hồ sơ → Quản lý/Admin duyệt/trả lại → áp dụng riêng những dòng đề nghị đã duyệt. Nếu một range được đề nghị đã đổi hoặc hết hạn, không cập nhật bất kỳ dòng nào. Không sửa kết quả IQC cũ, không bật/tắt LOT.
- In hai bảng tổng hợp chung (nhiều LOT/level) và tùy chọn phụ lục dữ liệu gốc; báo cáo lưu phiên bản, tác nhân, thời điểm. Bản lịch sử chỉ đọc.
- Nút **Hồ sơ cũ** vẫn mở hồ sơ theo một range của phiên bản trước nếu đã tạo. Không tự động chuyển hoặc xóa lịch sử cũ.

### Xác nhận LOT QC định lượng theo từng range (phiên bản cũ)

1. Sao lưu CSDL và chạy `Database/LotVerification.sql` một lần trên CSDL QC thử nghiệm. Script chỉ tạo bảng lưu hồ sơ và chỉ mục; không sửa range, kết quả hoặc trạng thái LOT đã có.
2. Vào **Thông tin QC**, chọn LOT rồi chọn đúng range thiết bị–xét nghiệm–level định lượng, bấm **Xác nhận LOT**.
3. Tab **Dữ liệu thực nghiệm**: nhập ngày/giá trị hoặc lấy IQC đúng ID range; không nhập trùng ID. Ghi lý do với điểm loại trừ, không tự loại chỉ vì vượt ngưỡng.
4. Tab **Thiết lập giới hạn và duyệt**: ghi phương pháp xét nghiệm, nguồn và giới hạn NSX (nhập nguyên IFU nếu có, không suy từ ±2SD), tiêu chí theo SOP khoa, Mean/SD đề xuất và căn cứ. CV tối đa là tùy chọn nếu SOP có quy định. Mean/SD thực nghiệm tính bằng SD mẫu (n−1); Range minh họa của PXN = Mean ± 2SD, khoảng Range = 4SD. Đây không phải quy tắc tự loại kết quả IQC.
5. Có thể dùng Mean/SD thực nghiệm, Mean mới + CV dài hạn (SD = |Mean| × CV/100), SD lịch sử, NSX/peer hoặc cách khác có giải trình. CV/SD lịch sử nhập từ nguồn đã được đánh giá phù hợp; không tự động gộp các LOT khác nồng độ.
6. Lưu nháp → gửi duyệt. Quản lý/Admin có thể phê duyệt hoặc yêu cầu sửa. Phê duyệt không tự đổi range. Chỉ thao tác **Áp dụng range đã duyệt** với xác nhận mới cập nhật Mean/SD PXN và Mean/SD đang dùng cho đúng range; không hồi cứu lại IQC cũ, không kích hoạt LOT, không đổi các kết quả bệnh nhân. Thông tin range thay đổi từ lúc lập hoặc LOT hết hạn sẽ chặn áp dụng. Từng bước lưu ảnh chụp dữ liệu và tác nhân, thời gian; bản lịch sử chỉ đọc.
7. Bấm **In hồ sơ** để in phiên bản đã lưu gồm 3 nhóm thông số, dữ liệu gốc, căn cứ và lịch sử. **In tổng hợp LOT** tạo hai bảng theo LOT và thiết bị đang chọn, chỉ bao gồm các range có hồ sơ đã duyệt/áp dụng mới nhất. Kiểm thử trên CSDL thử nghiệm trước khi dùng trong công việc thường quy.

Tham khảo: CLSI C24 (https://clsi.org/shop/standards/c24/); LABAC–SFBC 2026 (https://pubmed.ncbi.nlm.nih.gov/42720989/); Ellis et al., 2020 (https://pubmed.ncbi.nlm.nih.gov/32883061/); AACB consensus 2015 (https://pmc.ncbi.nlm.nih.gov/articles/PMC4745611/).
