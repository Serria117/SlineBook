namespace SlineBook.Desktop;

/// <summary>Vietnamese texts of the WPF windows, kept in one place for easy editing.</summary>
public static class UiText
{
    public const string AppName = "SLINE Kế toán";
    public const string LoginTitle = "Đăng nhập";
    public const string Version = "Phiên bản 0.1";
    public const string ServerLabel = "Máy chủ dữ liệu";
    public const string NoConnection = "Chưa cấu hình kết nối";
    public const string Change = "Đổi";
    public const string UserName = "Tên đăng nhập";
    public const string Password = "Mật khẩu";
    public const string RememberLogin = "Lưu thông tin đăng nhập";
    public const string Login = "Đăng nhập";
    public const string SignOut = "Đăng xuất";
    public const string Hello = "Xin chào,";
    public const string Connecting = "Đang kết nối…";
    public const string Testing = "Đang kiểm tra kết nối…";
    public const string CannotConnect = "Không kết nối được máy chủ dữ liệu:";

    public const string Company = "Đơn vị làm việc";
    public const string AddCompany = "Thêm doanh nghiệp";
    public const string Dataset = "Dữ liệu";
    public const string AddDataset = "Thêm dữ liệu";
    public const string OpenDataset = "Vào làm việc";
    public const string NoCompanyAdmin = "Chưa có doanh nghiệp. Bấm \"Thêm doanh nghiệp\" để bắt đầu.";
    public const string NoCompanyUser = "Bạn chưa được cấp quyền vào đơn vị nào.";
    public const string NoDatasetAdmin = "Đơn vị này chưa có dữ liệu. Bấm \"Thêm dữ liệu\".";
    public const string NoDatasetUser = "Bạn chưa được cấp quyền vào dữ liệu nào của đơn vị này.";

    public const string ConnectionTitle = "Kết nối máy chủ dữ liệu";
    public const string KindLocal = "Máy này";
    public const string KindServer = "Máy chủ";
    public const string KindVpn = "Qua VPN";
    public const string Host = "Máy chủ (tên miền hoặc IP)";
    public const string Port = "Cổng";
    public const string DbUser = "Tài khoản PostgreSQL";
    public const string DbPassword = "Mật khẩu PostgreSQL";
    public const string SavePassword = "Lưu mật khẩu (mã hóa DPAPI)";
    public const string RequireSsl = "Bắt buộc SSL";
    public const string TestConnection = "Kiểm tra";
    public const string Save = "Lưu";

    public const string MasterMissingTitle = "Khởi tạo cơ sở dữ liệu";
    public const string MasterMissing = "Máy chủ chưa có cơ sở dữ liệu sline_master. Tạo mới ngay bây giờ?";
    public const string MasterUpgradeTitle = "Nâng cấp cơ sở dữ liệu";
    public const string MasterUpgrade = "Cơ sở dữ liệu sline_master cần nâng cấp ({0} bước). Nên sao lưu trước khi nâng cấp. Tiếp tục?";
    public const string DatasetUpgrade = "Dữ liệu \"{0}\" cần nâng cấp để dùng với phiên bản này ({1}). Nên sao lưu trước khi nâng cấp. Tiếp tục?";
    public const string UpgradeSteps = "{0} bước cấu trúc";
    public const string UpgradePackage = "gói chế độ {0}";

    public const string FirstAdminTitle = "Tạo tài khoản quản trị";
    public const string FirstAdminIntro = "Đây là lần đầu dùng máy chủ này. Tạo tài khoản quản trị hệ thống để đăng nhập.";
    public const string DisplayName = "Tên hiển thị";
    public const string ConfirmPassword = "Nhập lại mật khẩu";
    public const string Create = "Tạo";
    public const string Cancel = "Hủy";

    public const string CreateDatasetTitle = "Thêm dữ liệu";
    public const string CreateCompanyTitle = "Thêm doanh nghiệp";
    public const string CompanyName = "Tên doanh nghiệp";
    public const string TaxCode = "Mã số thuế (không bắt buộc)";
    public const string Address = "Địa chỉ";
    public const string Alias = "Tên dữ liệu (không sửa được sau khi tạo)";
    public const string Regime = "Chế độ kế toán";
    public const string StartDate = "Ngày bắt đầu hạch toán";
    public const string FiscalMonth = "Tháng bắt đầu năm tài chính";
    public const string SuggestedAccounts = "Mở sẵn các tài khoản chi tiết gợi ý (TT99)";
    public const string Creating = "Đang tạo cơ sở dữ liệu…";
    public const string DbNameHint = "Tên cơ sở dữ liệu do hệ thống tự đặt theo mã số thuế của doanh nghiệp.";

    public const string ErrorTitle = "Lỗi";
    public const string ConfirmTitle = "Xác nhận";

    // Shell (P2)
    public const string MenuFile = "Tệp";
    public const string QuickCreate = "Lập chứng từ nhanh";
    public const string QuickCreateLabel = "+ Lập chứng từ nhanh ▾";
    public const string CollapseMenu = "Thu gọn menu";
    public const string ExpandMenu = "Mở rộng menu";
    public const string MenuBusiness = "Nghiệp vụ";
    public const string MenuReports = "Báo cáo";
    public const string MenuUtilities = "Tiện ích";
    public const string MenuHelp = "Trợ giúp";
    public const string SwitchDataset = "Đổi dữ liệu làm việc…";
    public const string BusyTitle = "Đang tải hóa đơn";
    public const string BusyCannotCloseTab = "Tab này đang tải hóa đơn từ cổng thuế. Hãy hủy lượt tải hoặc đợi tải xong rồi đóng tab.";
    public const string BusyCannotCloseApp = "Đang tải hóa đơn từ cổng thuế. Hãy hủy lượt tải hoặc đợi tải xong rồi thoát ứng dụng.";
    public const string BusyCannotSwitchDataset = "Đang tải hóa đơn từ cổng thuế. Hãy hủy lượt tải hoặc đợi tải xong rồi mới đổi đơn vị / dữ liệu làm việc.";
    public const string ConfirmSwitchDataset = "Đổi dữ liệu làm việc? Các tab đang mở sẽ được đóng và bạn quay lại màn hình chọn đơn vị.";
    public const string ConfirmSwitchDatasetUnsaved = "Đổi dữ liệu làm việc? Các tab đang mở sẽ được đóng và bạn quay lại màn hình chọn đơn vị." + "\n\n" + "Một số tab còn thay đổi chưa lưu, những thay đổi này sẽ bị mất nếu bạn tiếp tục.";
    public const string ConfirmChangeFiscalYear = "Đổi sang năm tài chính {0}? Các tab đang mở sẽ được đóng.";
    public const string ConfirmChangeFiscalYearUnsaved = "Đổi sang năm tài chính {0}? Các tab đang mở sẽ được đóng." + "\n\n" + "Một số tab còn thay đổi chưa lưu, những thay đổi này sẽ bị mất nếu bạn tiếp tục.";
    public const string ChangeFiscalYear ="Đổi năm tài chính…";
    public const string CloseAllTabs = "Đóng tất cả tab";
    public const string Exit = "Thoát";
    public const string About = "Giới thiệu SlineBook";
    public const string AboutText = "SlineBook – phần mềm kế toán cho doanh nghiệp vừa và nhỏ.\nPhiên bản 0.1 (đợt 1).";
    public const string SearchPlaceholder = "Tìm chức năng…  (Ctrl+K)";
    public const string SearchNoResult = "Không tìm thấy chức năng phù hợp.";
    public const string FiscalYearPrefix = "Năm";
    public const string Ready = "Sẵn sàng";
    public const string StatusDatabase = "CSDL";
    public const string StatusRegime = "Chế độ";
    public const string StatusUser = "Người dùng";
    public const string Connected = "Đã kết nối";
    public const string Minimize = "Thu nhỏ";
    public const string Maximize = "Phóng to";
    public const string CloseWindow = "Đóng";
    public const string CloseTab = "Đóng tab (Ctrl+W)";
    public const string PinTab = "Ghim tab";
    public const string UnpinTab = "Bỏ ghim tab";
    public const string CloseOtherTabs = "Đóng các tab khác";
    public const string CloseTabsToRight = "Đóng các tab bên phải";
    public const string OpenTabsHeader = "Tab đang mở";
    public const string ScrollTabsLeft = "Cuộn tab sang trái";
    public const string ScrollTabsRight = "Cuộn tab sang phải";
    public const string TabListTooltip = "Danh sách các tab đang mở";
    public const string PinnedTabHint = "Đã ghim";
    public const string UnsavedTitle = "Chưa lưu";
    public const string UnsavedCloseTab = "Tab \"{0}\" có thay đổi chưa lưu. Đóng và bỏ thay đổi?";
    public const string ConfirmExit = "Thoát SlineBook?";
    public const string FiscalYearTitle = "Chọn năm tài chính";
    public const string FiscalYearHint = "Các tab đang mở sẽ được đóng để làm việc với năm mới.";
    public const string Ok = "Đồng ý";

    // Create dataset – step 2 "Thiết lập nghiệp vụ" (P3)
    public const string StepGeneral = "1. Thông tin chung";
    public const string StepBusiness = "2. Thiết lập nghiệp vụ";
    public const string Next = "Tiếp";
    public const string Back = "Quay lại";
    public const string Sectors = "Lĩnh vực hoạt động";
    public const string SectorTrade = "Thương mại";
    public const string SectorService = "Dịch vụ";
    public const string SectorManufacturing = "Sản xuất";
    public const string SectorConstruction = "Xây lắp";
    public const string InventorySystem = "Hạch toán hàng tồn kho";
    public const string InventoryCosting = "Tính giá xuất kho";
    public const string InventoryCostingScope = "Áp dụng giá xuất kho";
    public const string VatMethod = "Phương pháp tính thuế GTGT";
    public const string VatFilingPeriod = "Kỳ kê khai thuế GTGT";
    public const string AccountingCurrency = "Đồng tiền hạch toán";
    public const string AccountingCurrencyValue = "VND – Đồng Việt Nam";
    public const string FxOutflowRate = "Tỷ giá xuất ngoại tệ";
    public const string Depreciation = "Khấu hao mặc định";
    public const string CostingPeriod = "Kỳ tính giá thành";
    public const string CostingMethod = "Phương pháp tính giá thành";
    public const string Decimals = "Số chữ số thập phân: số lượng · đơn giá · ngoại tệ";
    public const string PolicyConsistencyHint = "Phương pháp hạch toán tồn kho, giá xuất kho, thuế GTGT và tỷ giá xuất chỉ đổi được từ đầu năm tài chính mới (nguyên tắc nhất quán). Các thiết lập xem và sửa ở Hệ thống › Tùy chọn.";
    public const string Tt99PeriodicHint = "TT99: theo danh mục tài khoản v2, TK 611/631 bãi bỏ nên chưa có lựa chọn kiểm kê định kỳ.";
    public const string CreateDataset = "Tạo dữ liệu";

    public const string LookupTaxCode = "Lấy thông tin từ MST";
    public const string LookingUpTaxCode = "Đang tra cứu…";
    public const string TaxLookupNotFound = "Không tìm thấy thông tin doanh nghiệp theo mã số thuế này.";
    public const string TaxLookupApplied = "Đã lấy thông tin doanh nghiệp từ MST.";
    public const string TaxLookupInactiveWarning = "Đã lấy thông tin. Lưu ý trạng thái MST: {0}";
    public const string ConfirmOverwriteFromTaxCode = "Đã có tên hoặc địa chỉ doanh nghiệp. Bạn có muốn ghi đè bằng dữ liệu tra cứu từ MST không?";

    // Login & workspace selector redesign
    public const string AppTagline = "Phần mềm kế toán cho doanh nghiệp Việt Nam";
    public const string LoginSubtitle = "Đăng nhập để truy cập và làm việc với dữ liệu kế toán.";
    public const string FeatureMultiCompany = "Quản lý nhiều doanh nghiệp & bộ dữ liệu độc lập";
    public const string FeatureRegimes = "Hỗ trợ đầy đủ chế độ kế toán TT133, TT200, TT99";
    public const string FeatureSecurity = "Kết nối PostgreSQL an toàn, bảo mật cục bộ";
    public const string ChangeServer = "Đổi máy chủ";
    public const string SigningIn = "Đang đăng nhập…";
    public const string OpeningDataset = "Đang mở dữ liệu…";
    public const string ShowPassword = "Hiện mật khẩu";
    public const string HidePassword = "Ẩn mật khẩu";

    public const string WorkspaceTitle = "Chọn dữ liệu làm việc";
    public const string SearchCompanyPlaceholder = "Tìm tên doanh nghiệp, MST…";
    public const string SearchDatasetPlaceholder = "Tìm tên dữ liệu, CSDL…";
    public const string FilterAll = "Tất cả";
    public const string NoTaxCode = "Chưa có MST";
    public const string DatasetCountFormat = "{0} dữ liệu";
    public const string NoCompanyMatch = "Không tìm thấy doanh nghiệp phù hợp.";
    public const string NoDatasetMatch = "Không tìm thấy dữ liệu phù hợp với bộ lọc.";
    public const string SelectCompanyPrompt = "Chọn một doanh nghiệp ở danh sách bên trái để xem dữ liệu.";
    public const string Refresh = "Làm mới";
    public const string CurrentSelectionPrefix = "Đang chọn:";
    public const string NoDatasetSelected = "Chọn một bộ dữ liệu để bắt đầu làm việc.";
    public const string StartDateLabel = "Bắt đầu:";
    public const string UpdatedAtLabel = "Cập nhật:";
    public const string VatMethodLabel = "GTGT:";
    public const string VatDeduction = "Khấu trừ";
    public const string VatDirect = "Trực tiếp";
    public const string StatusProvisioning = "Đang khởi tạo";
    public const string RestoreWindow = "Khôi phục kích thước";
    public const string ClearSearch = "Xóa tìm kiếm";

    // Create dataset dialog redesign
    public const string CreateDatasetSubtitle = "Khởi tạo cơ sở dữ liệu kế toán mới cho đơn vị";
    public const string SectionGeneral = "Thông tin chung";
    public const string SectionBusiness = "Thiết lập nghiệp vụ";
    public const string SectionCosting = "Giá thành sản xuất / xây lắp";
    public const string DecimalQuantity = "Số lượng";
    public const string DecimalUnitPrice = "Đơn giá";
    public const string DecimalForeignAmount = "Nguyên tệ";
    public const string DecimalsTitle = "Số chữ số thập phân";
    public const string AliasShortLabel = "Tên dữ liệu";
    public const string AliasHint = "Không sửa được sau khi tạo. Tên CSDL do hệ thống tự đặt theo MST.";

    // Create company dialog redesign
    public const string CreateCompanySubtitle = "Khai báo pháp nhân mới để quản lý dữ liệu kế toán";

    // Dataset backup, restore, and delete
    public const string BackupDataset = "Sao lưu";
    public const string RestoreDataset = "Phục hồi";
    public const string DeleteDataset = "Xóa";
    public const string InfoTitle = "Thông báo";
    public const string BackingUpDataset = "Đang sao lưu dữ liệu…";
    public const string BackupSuccess = "Đã sao lưu dữ liệu \"{0}\" thành công.\nTệp: {1}";
    public const string BackupFileFilter = "Tệp sao lưu SlineBook (*.slinebak)|*.slinebak";
    public const string BackupDialogTitle = "Chọn nơi lưu tệp sao lưu dữ liệu";

    public const string RestoreDialogTitle = "Phục hồi dữ liệu";
    public const string RestoreDialogSubtitle = "Khôi phục bộ dữ liệu kế toán từ tệp sao lưu (.slinebak)";
    public const string RestoreTargetCompany = "Đơn vị đang chọn:";
    public const string RestoreSelectFile = "Tệp sao lưu (.slinebak)";
    public const string RestoreChooseFile = "Chọn tệp…";
    public const string RestoreInspecting = "Đang kiểm tra tệp sao lưu…";
    public const string RestoreBackupInfo = "Thông tin tệp sao lưu";
    public const string RestoreOwnerCompany = "Doanh nghiệp chủ dữ liệu:";
    public const string RestoreOwnerTaxCode = "MST chủ dữ liệu:";
    public const string RestoreOriginalAlias = "Tên dữ liệu gốc:";
    public const string RestoreRegime = "Chế độ kế toán:";
    public const string RestoreBackupDate = "Thời điểm sao lưu:";
    public const string RestoreModeTitle = "Hình thức phục hồi";
    public const string RestoreModeNew = "Tạo bộ dữ liệu mới trong đơn vị";
    public const string RestoreModeOverwrite = "Ghi đè vào bộ dữ liệu hiện có";
    public const string RestoreNewAliasLabel = "Tên dữ liệu mới";
    public const string RestoreOverwriteTargetLabel = "Chọn dữ liệu đích cần ghi đè";
    public const string RestoreOverwriteWarning = "Cảnh báo: toàn bộ dữ liệu hiện tại trong bộ dữ liệu được chọn sẽ bị thay thế hoàn toàn bởi bản sao lưu.";
    public const string RestoreConfirmOverwrite = "Bạn có chắc chắn muốn ghi đè dữ liệu \"{0}\" bằng bản sao lưu này? Dữ liệu hiện tại của \"{0}\" sẽ bị mất.";
    public const string RestoreAction = "Phục hồi dữ liệu";
    public const string RestoringDataset = "Đang phục hồi dữ liệu…";
    public const string RestoreSuccess = "Đã phục hồi dữ liệu \"{0}\" thành công.";

    public const string DeleteDialogTitle = "Xóa dữ liệu kế toán";
    public const string DeleteDialogSubtitle = "Xóa vĩnh viễn cơ sở dữ liệu khỏi máy chủ";
    public const string DeleteWarning = "Thao tác này sẽ xóa vĩnh viễn cơ sở dữ liệu PostgreSQL và không thể hoàn tác. Hãy chắc chắn bạn đã sao lưu trước khi xóa.";
    public const string DeleteDatasetNameLabel = "Tên dữ liệu:";
    public const string DeleteDatabaseNameLabel = "Cơ sở dữ liệu:";
    public const string DeleteConfirmPromptFormat = "Nhập chính xác tên dữ liệu \"{0}\" để xác nhận xóa:";
    public const string DeleteAction = "Xóa vĩnh viễn";
    public const string DeletingDataset = "Đang xóa dữ liệu…";
    public const string DeleteSuccess = "Đã xóa dữ liệu \"{0}\".";

    // Batch backup ("Sao lưu tất cả")
    public const string BackupAllDatasets = "Sao lưu tất cả";
    public const string BackupAllTitle = "Sao lưu tất cả dữ liệu";
    public const string BackupAllSubtitle = "Chọn các bộ dữ liệu cần sao lưu vào một thư mục";
    public const string BackupAllSelectAll = "Chọn tất cả";
    public const string BackupAllUnselectAll = "Bỏ chọn tất cả";
    public const string BackupAllSelectedCountFormat = "Đã chọn {0}/{1} dữ liệu";
    public const string BackupAllDestinationLabel = "Thư mục lưu tệp sao lưu";
    public const string BackupAllChooseFolder = "Chọn thư mục…";
    public const string BackupAllFolderPlaceholder = "Chưa chọn thư mục lưu…";
    public const string BackupAllNoDatasets = "Chưa có bộ dữ liệu nào để sao lưu.";
    public const string BackupAllStart = "Sao lưu đã chọn";
    public const string BackupAllProgressFormat = "Đang sao lưu {0}/{1}: {2}…";
    public const string BackupAllDoneSuccessFormat = "Đã sao lưu thành công {0}/{1} bộ dữ liệu.";
    public const string BackupAllDonePartialFormat = "Hoàn tất: thành công {0}/{1}, lỗi {2} bộ dữ liệu.";
    public const string BackupAllItemPending = "Chờ sao lưu";
    public const string BackupAllItemRunning = "Đang sao lưu…";
    public const string BackupAllItemSucceeded = "Thành công";
    public const string BackupAllItemFailed = "Lỗi";
    public const string BackupAllCancelled = "Đã hủy sao lưu.";
    public const string Close = "Đóng";
}
