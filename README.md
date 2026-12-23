# DriverBT 1.3.0

โปรแกรมภาษาไทยสำหรับ Windows 10/11 x64 ตรวจอุปกรณ์ที่ขาดไดรเวอร์ จับคู่ INF จาก Intel, Dell และโฟลเดอร์ผู้ผลิต พร้อมรายงานข้อผิดพลาด ต้องใช้สิทธิ์ผู้ดูแลและ WebView2 Runtime

[ดาวน์โหลด](https://github.com/cushyam555/DriverBT/releases) · [คู่มือ](GUIDE-TH.md) · [ประวัติรุ่น](CHANGELOG.md)

ไฟล์ EXE พกพา รวม .NET ในตัว ยังไม่มีลายเซ็นผู้เผยแพร่ ตรวจค่า SHA-256 ก่อนเปิดและเก็บข้อมูลสำรองต่างหากก่อนเปลี่ยนไดรเวอร์

## สร้างจากซอร์ส
ใช้ .NET 10 SDK แล้วรัน `dotnet publish -c Release -o dist` ที่โฟลเดอร์โครงการ
ไฟล์อยู่ที่ `dist/DriverBT.exe` ทดสอบเริ่มระบบบน Windows ด้วย `DriverBT.exe --smoke` ตรวจรหัสออก 0
ทดสอบหน้าจอจำลองด้วย Node.js 22 และ jsdom 26 ผ่าน `node ui-test.cjs`

ฟอนต์ Sarabun จาก Google Fonts ตาม OFL.txt

## แหล่งข้อมูล

ดัชนี models.tsv สร้างจาก XML ของ [Lenovo](https://download.lenovo.com/cdrt/td/catalogv2.xml), [HP](https://ftp.hp.com/pub/caps-softpaq/cmit/HPClientDriverPackCatalog.cab) และ [Dell](https://downloads.dell.com/catalog/DriverPackCatalog.cab) ด้วย `python tools/catalog.py lenovo.xml hp.xml dell.xml` หลังแตก CAB ใช้เป็นลิงก์ให้ผู้ใช้ตรวจรุ่นก่อนดาวน์โหลด
ดัชนี intel.json สร้างด้วย `python tools/intel.py SetupChipset.exe` จาก [Intel](https://downloadmirror.intel.com/925343/SetupChipset.exe) ใช้คู่กับ SHA-256 ใน Engine.cs แพ็กเกจชิปเซ็ตรุ่นเก่า [Dell YV36W](https://downloads.dell.com/FOLDER03386929M/3/Chipset_Driver_YV36W_WN32_10.1.2.10_A01.EXE) เป็นรุ่นปี 2015 สำหรับ Windows 10 ควรตรวจรุ่นเครื่องก่อนใช้
