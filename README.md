# DriverBT 1.2.0

โปรแกรมภาษาไทยสำหรับ Windows 10/11 x64 ดาวน์โหลด Intel Broadwell-DE จาก Dell โดยตรงเฉพาะ PCI 8086:6Fxx ที่ตรงกับ INF และขาดไดรเวอร์ ต้องมีอินเทอร์เน็ต สิทธิ์ผู้ดูแล และ [WebView2 Evergreen Runtime](https://developer.microsoft.com/microsoft-edge/webview2/)

[ดาวน์โหลด](https://github.com/cushyam555/DriverBT/releases) · [คู่มือ](GUIDE-TH.md) · [ประวัติรุ่น](CHANGELOG.md)

ไฟล์ EXE พกพา รวม .NET ในตัว ยังไม่มีลายเซ็นผู้เผยแพร่ ตรวจค่า SHA-256 ก่อนเปิดและเก็บข้อมูลสำรองต่างหากก่อนเปลี่ยนไดรเวอร์

## สร้างจากซอร์ส
ใช้ .NET 10 SDK แล้วรัน `dotnet publish -c Release -o dist` ที่โฟลเดอร์โครงการ
ไฟล์อยู่ที่ `dist/DriverBT.exe` ทดสอบเริ่มระบบบน Windows ด้วย `DriverBT.exe --smoke` ตรวจรหัสออก 0
ทดสอบหน้าจอจำลองด้วย Node.js 22 และ jsdom 26 ผ่าน `node ui-test.cjs`

ฟอนต์ Sarabun จาก Google Fonts ตาม OFL.txt
