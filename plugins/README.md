# Thư Mục Plugin Động (`plugins/`) — Live OCP

Thư mục này được `LangNghe.Server` (`PluginLoader`) tự động quét lúc khởi động bằng `AssemblyLoadContext` cô lập để nạp các tệp `*.dll` triển khai `ILangNghePlugin` (và tùy chọn `IBotPlugin`) mà **không cần biên dịch lại** `LangNghe.Core`, `LangNghe.AI`, hay `LangNghe.Server`.

## Cách thử nhanh Live OCP với `examples/LangNghe.SamplePlugin`
1. Biên dịch plugin mẫu:
   ```bash
   dotnet build examples/LangNghe.SamplePlugin/LangNghe.SamplePlugin.csproj -c Release
   ```
2. Chép tệp `examples/LangNghe.SamplePlugin/bin/Release/net10.0/LangNghe.SamplePlugin.dll` vào thư mục `plugins/`.
3. Khởi động lại `LangNghe.Server` và mở `GET /api/plugins` để thấy `"LangNghe Sample Extension Pack"` cùng chiến lược Bot `"AggressiveBuilder"` đã được đăng ký sống.
