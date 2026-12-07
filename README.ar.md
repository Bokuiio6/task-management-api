# Khaled Tasks API

العربية | [English](README.md)

واجهة برمجية (REST API) لإدارة المهام، مبنية بـ ASP.NET Core 8 و EF Core و SQLite. المشروع بيغطي الحاجات اللي بتفرق في أي باك إند حقيقي: مصادقة JWT بدورين، تدوير الـ refresh token، قواعد ملكية للمهام، فلترة وترتيب وتقسيم صفحات، تحقق من المدخلات، وشكل واحد موحد لكل الأخطاء.

مشروع شخصي عملته عشان أطبّق تصميم الباك إند من الأول للآخر، وبيشتغل بأمرين.

## المزايا

- **مصادقة JWT.** الـ access token عمره 15 دقيقة. الـ refresh token عمره 7 أيام، وبيتدوّر مع كل استخدام، ومحفوظ في قاعدة البيانات كـ SHA-256 hash بس.
- **كشف إعادة استخدام الـ refresh token.** لو توكن اتدوّر رجع تاني، كل جلسات المستخدم ده بتتلغي.
- **دورين.** `Member` و `Admin`، مطبقين بـ `[Authorize(Roles = ...)]` و policy.
- **قواعد الملكية.** العضو بيشوف ويعدّل مهامه بس. لو طلب مهمة حد تاني بيرجع 404 مش 403، عشان الـ API ما يأكدش إن المهمة موجودة. الأدمن بيشوف كل حاجة ويقدر يفلتر بالمستخدم.
- **CRUD كامل للمهام** بحالة وأولوية وتاريخ استحقاق ووصف.
- **قائمة المهام** بفلترة (`status` و `priority` و `search` و `dueFrom` و `dueTo` و `ownerId`)، وترتيب (`sortBy` و `sortDir`)، وتقسيم صفحات (`page` و `pageSize`)، وبرجوع العدد الكلي وعدد الصفحات.
- **تحقق من المدخلات** بالـ data annotations، ويرجع `ValidationProblemDetails` فيه أخطاء كل حقل.
- **معالجة أخطاء مركزية.** middleware واحد بيحوّل كل خطأ لـ `application/problem+json` حسب RFC 9457 ومعاه `traceId`.
- **Swagger UI** ومربوط فيه bearer، تقدر تعمل authorize وتنادي أي endpoint من المتصفح.
- **36 اختبار تكامل** بيشغّلوا الـ pipeline الحقيقي على قاعدة SQLite في الذاكرة.

## التقنيات

| الجزء | الاختيار |
| --- | --- |
| التشغيل | .NET 8 / ASP.NET Core 8 |
| البيانات | EF Core 8 مع SQLite و migrations بالكود |
| المصادقة | JWT bearer و `PasswordHasher<T>` لكلمات السر |
| التوثيق | Swashbuckle 6 (Swagger UI + OpenAPI 3) |
| الاختبارات | xUnit و `Microsoft.AspNetCore.Mvc.Testing` |

## التشغيل

محتاج .NET 8 SDK.

```bash
git clone <رابط المستودع>
cd task-management-api
dotnet restore
dotnet run --project src/KhaledTasks.Api
```

بعدين افتح <http://localhost:5080/swagger>.

قاعدة البيانات بتتعمل وتتحدّث مع التشغيل. في بيئة التطوير بيتعمل حسابين:

| الحساب | الإيميل | كلمة السر | الدور |
| --- | --- | --- | --- |
| الأدمن | `admin@khaledtasks.local` | `Admin#12345` | Admin |
| عضو تجريبي | `demo@khaledtasks.local` | `Demo#12345` | Member |

العضو التجريبي معاه 4 مهام جاهزة. الحسابين دول موجودين في بيئة التطوير بس.

## أمثلة على الاستخدام

```bash
# تسجيل الدخول
curl -s http://localhost:5080/api/auth/login \
  -H "Content-Type: application/json" \
  -d '{"email":"demo@khaledtasks.local","password":"Demo#12345"}'

# خد accessToken من الرد وبعدين
curl -s "http://localhost:5080/api/tasks?status=Todo&sortBy=Priority&sortDir=Desc&page=1&pageSize=5" \
  -H "Authorization: Bearer <accessToken>"

# إنشاء مهمة
curl -s -X POST http://localhost:5080/api/tasks \
  -H "Authorization: Bearer <accessToken>" \
  -H "Content-Type: application/json" \
  -d '{"title":"تجهيز قائمة النشر","priority":"High","dueDateUtc":"2026-12-20T09:00:00Z"}'
```

## الـ Endpoints

| الميثود | المسار | مين يقدر | ملاحظات |
| --- | --- | --- | --- |
| POST | `/api/auth/register` | أي حد | بيعمل عضو ويرجع أول زوج توكنات |
| POST | `/api/auth/login` | أي حد | بيرجع access token و refresh token |
| POST | `/api/auth/refresh` | معاه refresh token | بيدوّر الـ refresh token |
| POST | `/api/auth/logout` | مسجل دخول | بيلغي الـ refresh token اللي بيتبعت |
| GET | `/api/auth/me` | مسجل دخول | بيانات المستخدم الحالي |
| GET | `/api/tasks` | مسجل دخول | قائمة بفلترة وترتيب وصفحات |
| GET | `/api/tasks/{id}` | صاحب المهمة أو الأدمن | |
| POST | `/api/tasks` | مسجل دخول | الأدمن يقدر يحدد `ownerId` |
| PUT | `/api/tasks/{id}` | صاحب المهمة أو الأدمن | بيستبدل الحقول القابلة للتعديل |
| PATCH | `/api/tasks/{id}/status` | صاحب المهمة أو الأدمن | الحالة بس |
| DELETE | `/api/tasks/{id}` | صاحب المهمة أو الأدمن | |
| GET | `/api/admin/users` | أدمن | |
| PATCH | `/api/admin/users/{id}/role` | أدمن | بيرفض تنزيل آخر أدمن |

## تنظيم المشروع

```
src/KhaledTasks.Api
├── Controllers      طبقة HTTP رفيعة، controller لكل جزء
├── Contracts        records الطلبات والردود مع قواعد التحقق
├── Services         AuthService و TaskService و TokenService (قواعد العمل هنا)
├── Domain           AppUser و TaskItem و RefreshToken والـ enums
├── Data             AppDbContext و migrations و seeder
└── Infrastructure   middleware الـ problem details وأنواع الأخطاء ومساعدات الـ claims
```

الـ Controllers بتحوّل HTTP لنداءات على الـ services وبس. قواعد الملكية وتدوير التوكنات وبناء الاستعلامات كلها في الـ services، وده اللي بيخليها قابلة للاختبار من غير سيرفر.

### مسار المصادقة

1. `POST /api/auth/register` أو `/login` بيرجع access token (JWT، 15 دقيقة) و refresh token (64 بايت عشوائية، 7 أيام).
2. العميل بيبعت الـ access token في هيدر `Authorization: Bearer <token>`.
3. لما ينتهي، `POST /api/auth/refresh` بيستبدل الـ refresh token بزوج جديد. التوكن القديم بيتلغى وبيتربط بالبديل.
4. لو توكن ملغي اتبعت تاني، الـ API بيعتبره مسروق: بيلغي كل الـ refresh tokens النشطة للمستخدم ده ويرجع 401.

الـ refresh tokens بتتخزن كـ SHA-256 hash، فلو قاعدة البيانات اتسربت مش هينفع حد يستخدمها كجلسة شغالة. تشفير كلمات السر بـ `PasswordHasher<T>` من ASP.NET Core (PBKDF2 مع salt لكل مستخدم).

### الأخطاء

كل خطأ بيرجع `application/problem+json`:

```json
{
  "type": "https://httpstatuses.io/404",
  "title": "Resource not found.",
  "status": 404,
  "detail": "Task 42 was not found.",
  "instance": "/api/tasks/42",
  "traceId": "0HNQKH55L6NQ7:00000001"
}
```

أخطاء التحقق بتضيف كائن `errors` مفيهوش كل حقل. أي استثناء غير متوقع بيرجع 500 بنفس الشكل، والـ stack trace بيظهر في بيئة التطوير بس.

## الاختبارات

```bash
dotnet test
```

36 اختبار كلهم ناجحين. بيغطوا التسجيل، الدخول، كلمة السر الغلط، تدوير التوكن، كشف إعادة الاستخدام، تسجيل الخروج، فحص الأدوار، الـ endpoints الخاصة بالأدمن، CRUD المهام، عزل الملكية، الفلترة، البحث، الترتيب، تقسيم الصفحات، والتحقق من المدخلات. الكلاس `ApiFactory` بيستبدل ملف SQLite بقاعدة في الذاكرة وبيشغّل `Program` الحقيقي، فالميدلوير والمصادقة و EF Core كلهم بيشتغلوا فعلاً.

## الإعدادات

| المفتاح | المعنى |
| --- | --- |
| `ConnectionStrings:Default` | اتصال SQLite |
| `Jwt:Issuer` و `Jwt:Audience` | مُصدر التوكن والجمهور |
| `Jwt:Key` | مفتاح التوقيع، 32 بايت على الأقل |
| `Jwt:AccessTokenMinutes` | عمر الـ access token |
| `Jwt:RefreshTokenDays` | عمر الـ refresh token |
| `Admin:Email` و `Admin:Password` | الحساب اللي بيتعمل أول تشغيل |
| `SeedDemoData` | بيعمل العضو التجريبي والمهام (تطوير بس) |

`appsettings.Development.json` فيه مفتاح توقيع مؤقت وكلمات سر الحسابات التجريبية عشان المشروع يشتغل من غير أي إعداد. والـ API بيرفض يشتغل بره بيئة التطوير طالما المفتاح المؤقت ده مستخدم. لأي استخدام حقيقي، حدّد القيم بـ user secrets أو متغيرات بيئة:

```bash
dotnet user-secrets set "Jwt:Key" "<نص عشوائي طويل>" --project src/KhaledTasks.Api
dotnet user-secrets set "Admin:Password" "<كلمة سر قوية>" --project src/KhaledTasks.Api
```

## اللي مش موجود

مفيش pipeline نشر، ولا Docker، ولا rate limiting. النطاق كان الـ API نفسه: المصادقة، الملكية، الاستعلامات، الأخطاء، والاختبارات. SQLite عشان المشروع يشتغل في أي مكان؛ وطبقة البيانات EF Core، فالانتقال لـ PostgreSQL أو SQL Server تغيير provider و migration جديدة.
