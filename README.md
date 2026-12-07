# bydShare

بث شاشة جوال أندرويد إلى شاشة سيارة BYD (DiLink) عبر هوتسبوت الجوال، بأقل تأخير وأعلى صفاء، بدون متصفح.
تطبيقان أصليان (.NET MAUI / net10.0-android) وبروتوكول خاص فوق TCP: ترميز وفك ترميز بالعتاد (MediaCodec) بالطرفين.

> الحالة: المرحلتان 1 و2 (البروتوكول + الفيديو مع إدخال IP يدوي). اللمس، الصوت، الاتصال التلقائي، التدوير: مراحل لاحقة (انظر `Cast/IInputInjector.cs` و`Mirror/MirrorClient.cs` كنقاط ربط).

## الهيكل

```
BydShare.sln, global.json (SDK 10.0.404), Directory.Build.props
src/BydShare.Protocol/      مكتبة net10.0: ترويسة الحزم، الحمولات، PacketReader/PacketWriter، VideoSizing
src/BydShare.Sender/        تطبيق الجوال (MediaProjection + MediaCodec encoder + خادم TCP)، API 29+
src/BydShare.Receiver/      تطبيق الشاشة (SurfaceView + MediaCodec decoder + MirrorClient)، API 24+
tests/BydShare.Protocol.Tests/   اختبارات xUnit
```

البروتوكول: `[type:1][flags:1][len:4 BE][pts_us:8 BE][payload]` على المنفذ 27183 (خدمة NSD: `_bydshare._tcp`).

## البناء

```
dotnet test tests/BydShare.Protocol.Tests
dotnet build src/BydShare.Sender -c Debug
dotnet build src/BydShare.Receiver -c Debug
```

المتطلبات: .NET SDK 10.0.404 مع workload ‏`maui-android`، وAndroid SDK (`C:\Android\Sdk`) وJDK 17 (يُضبطان في `Directory.Build.props` إن وُجدا).
ملفات APK الناتجة:

- `src/BydShare.Sender/bin/Debug/net10.0-android/com.bydshare.sender-Signed.apk`
- `src/BydShare.Receiver/bin/Debug/net10.0-android/com.bydshare.receiver-Signed.apk`

## التثبيت

- على الجوال: `adb install -r com.bydshare.sender-Signed.apk`
- على الشاشة: `adb connect <ip>` ثم `adb install -r com.bydshare.receiver-Signed.apk`، أو انسخ الـ APK على فلاشة وثبّته من مدير الملفات.

## الاستخدام

1. فعّل هوتسبوت الجوال، وصِل شاشة السيارة به.
2. على الجوال افتح BydShare Phone واضغط «ابدأ البث» ووافق على التقاط الشاشة (يظهر عنوان الجوال والمنفذ في الصفحة).
3. على الشاشة افتح BydShare Screen؛ يُعبّأ عنوان الجوال تلقائياً (بوابة الشبكة)، ثم اضغط «اتصال».
4. اضغط الزاوية العلوية لإظهار/إخفاء قراءة RTT وfps.

عند انقطاع الاتصال تعيد الشاشة المحاولة تلقائياً دون موافقة جديدة طالما خدمة الجوال تعمل.

## ملاحظات

- موافقة التقاط الشاشة مطلوبة في كل جلسة على الجوال (قيد أندرويد).
- تطبيقات DRM تعطي شاشة سوداء، وصوت توجيهات الخرائط لا يُلتقط (مراحل لاحقة).
- لم يُجرَّب على أجهزة حقيقية بعد (البناء والاختبارات فقط).
