# Database Core

# [English](README.md) | [Tiếng Việt](README_VI.md)[cite: 1, 2]

## Giới thiệu
- Được phát triển song song với [Community Script Hook V .NET Core](https://github.com/Nozomu-san/CommunityScriptHookVDotNetCore), DatabaseCore là một thiết kế dựa trên Json để tổ chức dữ liệu.
- Đảm bảo không có các bản dựng không an toàn.

## Vai trò
- Trên mô hình một chiều gồm 6 cơ sở hạ tầng: *Chủ nhà - Bộ não trung tâm - Nội dung mở rộng - Thư viện động - Lớp kế thừa - Dữ liệu con người đọc được*, cả 2 dự án đều thuộc cơ sở hạ tầng *Thư viện động*.

## Các thành phần

### StandardDataPipeline (Bộ xử lý quy trình cơ sở dữ liệu)
- Xử lý cơ sở dữ liệu bất đồng bộ: Điều này rất quan trọng đối với các tựa game sandbox như GTA V.

### StandardJsonConfiguration (Bộ xử lý Cấu hình Json)
- Có 3 loại cơ sở dữ liệu khi sử dụng với *Lớp kế thừa*, bao gồm cấu hình, tiện ích bổ sung và lai giữa cả hai. Một loại chỉ đơn giản là cấu hình cách mod hoạt động, một loại là các tiện ích bổ sung để mod hoạt động dựa trên các công thức đã biết, và một loại là sự kết hợp của cả hai, dùng cho các trường hợp mà 1 công thức là không đủ.

## Yêu cầu

### Dành cho Người dùng cuối
- [Community Script Hook V .NET Core](https://github.com/Nozomu-san/CommunityScriptHookVDotNetCore).
- [.NET Core Runtime](https://dotnet.microsoft.com/en-us/download/dotnet).
- [.NET Host](https://www.nuget.org/packages/Microsoft.NETCore.App.Host.win-x64).

### Dành cho Đồng phát triển (Được khuyến nghị vì tôi luôn bận rộn)
- [Visual Studio 2026](https://visualstudio.microsoft.com) hoặc [Visual Studio Insiders](https://visualstudio.microsoft.com/insiders).
- [.NET Core SDK](https://dotnet.microsoft.com/en-us/download/dotnet) (chỉ yêu cầu đối với các bản Previews, đối với bản Release thì phần này đã được tích hợp sẵn trong Trình cài đặt Visual Studio).