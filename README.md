# حان الآن وقت الصلاة — It's Time to Pray

> **الترخيص:** هذا المشروع مرخّص برخصة **MIT** — نصّها الكامل في ملف
> [`LICENSE`](LICENSE)، ويجوز استخدامه وتعديله ونشره مع إبقاء إشعار الحقوق.
>
> © 2026 محمد الدليمي — جميع الحقوق محفوظة · تم التعديل بواسطة محمد الدليمي.

تطبيق مفتوح المصدر لحساب مواقيت الصلاة اليومية يعمل على **أندرويد وويندوز**، مبني بـ .NET MAUI،
بدون حسابات وبدون إنترنت — كل الحسابات تجري محلياً على الجهاز.

> **المرحلة الأولى:** مواقيت الصلاة الخمس + الشروق + العدّاد للصلاة القادمة + التاريخ الميلادي والهجري
> مع دعم كامل للعربية والإنجليزية (RTL/LTR) وإتاحة الوصول (TalkBack / NVDA / Jieshuo).
> البنية الحالية مصمّمة لاستقبال القرآن والأذكار والقبلة لاحقاً **دون إعادة بناء**.

---

## المزايا

- **مواقيت دقيقة**: خوارزمية فلكية داخلية (بدون خدمات خارجية)، مطابقة لمرجع Aladhan خلال **دقيقة واحدة**
  في كل الاختبارات — انظر «التحقق من الدقة» أدناه.
- **15 طريقة حساب** (رابطة العالم الإسلامي، أم القرى، الهيئة المصرية، كراتشي، ISNA، طهران، دبي،
  الكويت، قطر، سنغافورة، الديانة التركية، لجنة رؤية الهلال، إندونيسيا، المغرب، الجزائر)
  + مذهبان للعصر (الجمهور / الحنفي) + **تعديل يدوي بالدقائق** لكل صلاة على حدة.
- **تاريخ هجري** مع تعديل يدوي ± يومين لمطابقة الرؤية المحلية.
- **مدينة يدوية** من قائمة مضمّنة (~330 مدينة) **أو GPS** — الموقع اختياري تماماً.
- **إشعارات لكل صلاة** على حدة (تفعيل/تعطيل لكل صلاة)، صوت/اهتزاز، وتذكير مسبق بالدقائق.
- **خصوصية كاملة**: لا حسابات، لا تتبّع، لا إنترنت — الموقع يُطلب بإذن فقط ويُستخدم محلياً.
- **إتاحة الوصول**: قراءة الشاشة، ترتيب منطقي للتنقل بلوحة المفاتيح، تسميات ووصف لكل عنصر،
  تكبير النص حسب إعدادات النظام، ودعم كامل للاتجاهين.

---

## المتطلبات لبناء المشروع

| المكوّن | الإصدار |
|---|---|
| .NET SDK | 10.0 (LTS) |
| حزم MAUI | `maui-android` + `maui-windows` |
| JDK | 21 (لبناء أندرويد) |
| Android SDK | Platform 36 + Build-Tools (`ANDROID_HOME`) — أقل إصدار مدعوم: Android 6.0 (API 23) |
| ويندوز | Windows SDK 10.0.19041 أو أحدث |

---

## خطوات البناء

```powershell
# 1) تثبيت حزم MAUI (مرة واحدة)
dotnet workload restore

# 2) بناء المكتبة الأساسية + تشغيل الاختبارات (58 اختبار)
dotnet test tests/ItsTimeToPray.Core.Tests/ItsTimeToPray.Core.Tests.csproj

# 3) بناء الحلية كاملة (كل المشاريع + المنصتين معاً)
dotnet build ItsTimeToPray.slnx

# 4) بناء التطبيق لمنصة واحدة
dotnet build src/ItsTimeToPray.App -f net10.0-android
dotnet build src/ItsTimeToPray.App -f net10.0-windows10.0.19041.0

# 5) تغليف حزم قابلة للتثبيت
dotnet publish src/ItsTimeToPray.App -f net10.0-android -c Release -p:AndroidPackageFormats=apk   # APK موقّع
dotnet publish src/ItsTimeToPray.App -f net10.0-windows10.0.19041.0 -c Release   # حزمة MSIX

# 6) التشغيل (جهاز/محاكي أندرويد متصل، أو ويندوز مباشرة)
dotnet build src/ItsTimeToPray.App -t:Run -f net10.0-android
dotnet build src/ItsTimeToPray.App -t:Run -f net10.0-windows10.0.19041.0
```

> **مخرجات الحزم:** أندرويد في `src/ItsTimeToPray.App/bin/<Configuration>/net10.0-android/publish/`
> (`com.itstimetopray.app-Signed.apk`)، وويندوز MSIX في `src/ItsTimeToPray.App/AppPackages/`.

> **توقيع حزمة ويندوز:** تُوقَّع MSIX بشهادة تطوير ذاتية (`CN=ItsTimeToPray Dev`) محفوظة في
> `Cert:\CurrentUser\My` ومشمولة في `Cert:\LocalMachine\TrustedPeople`، وبياناتها في
> `PackageCertificateThumbprint` داخل ملف csproj. على جهاز جديد أنشئ الشهادة أولاً:
>
> ```powershell
> $cert = New-SelfSignedCertificate -Type Custom -Subject 'CN=ItsTimeToPray Dev' `
>   -KeyUsage DigitalSignature -KeyAlgorithm RSA -KeyLength 2048 `
>   -CertStoreLocation Cert:\CurrentUser\My -NotAfter (Get-Date).AddYears(3)
> # ضع بصمة $cert.Thumbprint في PackageCertificateThumbprint، ثم:
> Export-Certificate -Cert $cert -FilePath tools\ItsTimeToPray.DevSign.cer
> Import-Certificate -FilePath tools\ItsTimeToPray.DevSign.cer -CertStoreLocation Cert:\LocalMachine\TrustedPeople
> ```
>
> أو تخطَّ التوقيع مؤقتاً بـ `-p:AppxPackageSigningEnabled=false` (تبقى الحزمة غير قابلة للتثبيت حتى تُوقَّع).

---

## هيكل المشروع

```
its_time_to_pray/
├── ItsTimeToPray.slnx
├── src/
│   ├── ItsTimeToPray.Core/          # محرك الحساب (net10.0، بلا اعتماد على الواجهة)
│   │   ├── Calculations/            # الحساب الفلكي + الصلاة القادمة
│   │   ├── Models/                  # الطرق، الإعدادات، النماذج
│   │   ├── Hijri/                   # تحويل التاريخ الهجري
│   │   ├── Cities/                  # مستودع المدن (JSON مضمّن)
│   │   └── Resources/cities.json    # ~330 مدينة بأسماء ثنائية + مناطق زمنية IANA
│   └── ItsTimeToPray.App/           # تطبيق MAUI (أندرويد + ويندوز)
│       ├── Resources/Languages/     # التوطين ar/en + أداة الترجمة في XAML
│       ├── Services/                # الإعدادات، جدولة الصلاة، الإشعارات
│       ├── Pages/                   # الرئيسية، الإعدادات، اختيار المدينة
│       └── Platforms/               # إشعارات أندرويد (AlarmManager) وويندوز (Toasts)
├── tests/ItsTimeToPray.Core.Tests/  # 58 اختبار xunit
└── tools/ItsTimeToPray.Validate/    # مقارنة النتائج مع مرجع Aladhan
```

### لماذا المكتبة الأساسية منفصلة؟

`ItsTimeToPray.Core` مشروع مستقل **بلا أي اعتماد على MAUI** — يُختبر بسرعة، ويُعاد استخدامه
في أي واجهة مستقبلية (تطبيق سطح مكتب، ويب، أو امتدادات إسلامية جديدة) دون تعديل.

---

## التحقق من الدقة

```powershell
dotnet run --project tools/ItsTimeToPray.Validate
```

أداة تقارن نتائج الحاسب بمرجع [Aladhan](https://aladhan.com) لنفس التاريخ والإحداثيات وطريقة الحساب
ومذهب العصر. القيم المرجعية مثبّتة أيضاً كاختبار (`ReferenceTimesTests`) بسماحية دقيقتين:

| الحالة | النتيجة |
|---|---|
| مكة 2026-06-15 (أم القرى) | ✅ فرق ≤ 1 دقيقة |
| القاهرة 2026-03-20 (المصرية) | ✅ فرق ≤ 1 دقيقة |
| لندن 2026-06-21 (خط عرض عالٍ) | ✅ فرق ≤ 1 دقيقة |

اختبارات أخرى تغطي: الترتيب الزمني، خطوط العرض القطبية (ليل/نهار قطبي)، الدورات العالية،
التاريخ الهجري وتعديله، البحث في المدن، وصحة المناطق الزمنية لكل مدينة.

---

## الخصوصية

- لا تسجيل دخول، لا حسابات، لا تتبّع، لا إرسال لأي بيانات.
- الموقع يُطلب فقط عند تفعيل «استخدام موقعي الحالي»، ويُستخدم لحساب المواقيت محلياً.
- قائمة المدن مضمّنة داخل التطبيق — لا خدمات جغرافيا خارجية.
- كل الإعدادات محفوظة محلياً على الجهاز فقط.

---

## إتاحة الوصول

- **أندرويد**: TalkBack — تسميات عربية/إنجليزية لكل زر، وصف للعدّاد وقائمة المواقيت،
  ترتيب قراءة منطقي، رسائل تنبيه قابلة للنطق.
- **ويندوز**: NVDA / Jieshuo — تنقل بلوحة المفاتيح (Tab / Shift+Tab)، أهداف بصرية واضحة،
  قراءة صحيحة للاتجاه RTL/LTR.
- تكبير النص حسب إعدادات النظام دون كسر التخطيط.

---

## خارطة الطريق

- [x] المرحلة 0: المحرك والاختبارات والتحقق من الدقة
- [ ] المرحلة 1: واجهات مواقيت الصلاة (الرئيسية، الإعدادات، المدينة) + الإشعارات + التوطين
- [ ] المرحلة 2: القرآن، الأذكار، اتجاه القبلة
- [ ] مرحلة لاحقة: iOS / macOS (بنفس قاعدة الكود)
