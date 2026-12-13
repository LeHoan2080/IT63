namespace BookSalesCore.ViewModels.Shared;

// Một bước trên thanh trạng thái.
public record StatusStep(string Key, string Label);

// Thanh trạng thái nằm ngang (góc phải phía trên màn hình chứng từ).
// Steps là luồng chính; Exception là trạng thái ngoài luồng (ví dụ Đã hủy) chỉ hiện khi đang ở trạng thái đó.
public class StatusBarViewModel
{
    public IReadOnlyList<StatusStep> Steps { get; init; } = [];

    public StatusStep? Exception { get; init; }

    public string Current { get; init; } = string.Empty;
}

// Tên hiển thị, màu và thanh trạng thái của các loại chứng từ, dùng chung cho mọi màn hình.
public static class DocumentStatus
{
    private static readonly StatusStep Cancelled = new("Cancelled", "Đã hủy");

    private static readonly StatusStep[] SalesOrderSteps =
    [
        new("Draft", "Bản nháp"),
        new("Sent", "Đã gửi"),
        new("Confirmed", "Đã xác nhận")
    ];

    private static readonly StatusStep[] ReceiptSteps =
    [
        new("Draft", "Nháp"),
        new("Pending", "Chờ xác nhận"),
        new("Confirmed", "Đã xác nhận")
    ];

    private static readonly StatusStep[] IssueSteps =
    [
        new("Draft", "Nháp"),
        new("Pending", "Chờ hoàn thành"),
        new("Completed", "Đã hoàn thành")
    ];

    // Đơn trả hàng bán: Nháp -> Chờ duyệt -> Đã duyệt (SalesManager duyệt mới sinh phiếu nhập kho).
    private static readonly StatusStep[] ReturnSteps =
    [
        new("Draft", "Nháp"),
        new("Sent", "Chờ duyệt"),
        new("Confirmed", "Đã duyệt")
    ];

    public static StatusBarViewModel ReturnBar(string status) =>
        new() { Steps = ReturnSteps, Exception = Cancelled, Current = status };

    public static string ReturnLabel(string status) => Label(ReturnSteps, status);

    public static string ReceiptTypeLabel(string receiptType) =>
        receiptType == "SalesReturn" ? "Nhập trả hàng bán" : "Nhập mua hàng";

    public static StatusBarViewModel SalesOrderBar(string status) =>
        new() { Steps = SalesOrderSteps, Exception = Cancelled, Current = status };

    public static StatusBarViewModel ReceiptBar(string status) =>
        new() { Steps = ReceiptSteps, Current = status };

    public static StatusBarViewModel IssueBar(string status) =>
        new() { Steps = IssueSteps, Exception = Cancelled, Current = status };

    public static string ReceiptLabel(string status) => Label(ReceiptSteps, status);

    public static string IssueLabel(string status) => Label(IssueSteps, status);

    // Lớp CSS của nhãn trạng thái (status-badge).
    public static string BadgeClass(string status) => status switch
    {
        "Draft" => "status-draft",
        "Pending" or "Sent" => "status-sent",
        "Confirmed" or "Completed" => "status-confirmed",
        "Cancelled" => "status-cancelled",
        _ => "status-draft"
    };

    private static string Label(IEnumerable<StatusStep> steps, string status) =>
        steps.FirstOrDefault(s => s.Key == status)?.Label
        ?? (status == Cancelled.Key ? Cancelled.Label : status);
}

// Hộp thoại "Mở lại" chứng từ kho (nhập lý do rồi gửi về action Reopen).
public class ReopenModalViewModel
{
    public string Controller { get; init; } = string.Empty;
    public long Id { get; init; }
    public string DocumentNumber { get; init; } = string.Empty;

    // Giải thích ảnh hưởng tồn kho khi mở lại.
    public string Warning { get; init; } = string.Empty;
}

// Lần mở lại gần nhất của chứng từ (đọc từ nhật ký thao tác).
public class ReopenInfoViewModel
{
    public string? ReopenedBy { get; init; }
    public DateTime ReopenedAt { get; init; }
    public string? Reason { get; init; }
}
