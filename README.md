# FlightBooking — שרת

## תיאור המערכת

מערכת הזמנת כרטיסי טיסה: Web API לניהול טיסות, מושבים והזמנות.
המערכת מאפשרת חיפוש וסינון טיסות, בחירת מושב פנוי, תשלום מדומה,
והשלמת הזמנה עם העדפות אוכל וכשרות ופרטי נוסע.

הפרויקט בנוי בארבע שכבות:

- `FlightBooking.Core` — ישויות, DTOs, enums, ממשקי השירותים והריפוזיטוריז,
  ו-`SeatFactory` שיוצר את מושבי הטיסה.
- `FlightBooking.Data` — `DbContext`, קונפיגורציות Fluent API, ריפוזיטוריז,
  migrations ו-seed data.
- `FlightBooking.Service` — לוגיקה עסקית, מיפוי ב-AutoMapper, שירות תשלום מדומה.
- `FlightBooking.API` — Controllers, Middleware, `Program.cs`.

**כיוון התלויות:** Core לא מפנה לאף פרויקט. Data מפנה ל-Core. Service מפנה
ל-Core. API מפנה ל-Service ול-Core, ומכיר את Data רק לצורך רישום השירותים
ב-`Program.cs`. ה-Controllers מזריקים שירותים בלבד — לא `DbContext`.

טכנולוגיות: .NET 9, ASP.NET Core Web API, EF Core 9, PostgreSQL,
JWT, AutoMapper, NLog, xUnit + Moq.

---

## המשאב המוגבל — המושב

המשאב שעליו מתחרים הוא **המושב**. אין שדה קיבולת על טיסה — מקום פנוי
הוא מקום פנוי, ומקור האמת היחיד הוא שורת המושב עצמה.

התחרות נוצרת בין הרגע שבו משתמש רואה מושב כפנוי ובוחר אותו, לבין הרגע
שבו ההזמנה נשמרת. בחלון הזה משתמש אחר יכול לתפוס את אותו מושב.

המערכת פותרת זאת ב-**optimistic concurrency**:

- לכל מושב יש `RowVersion` (`uint`) הממופה לעמודת המערכת `xmin` של
  PostgreSQL באמצעות `IsRowVersion()`.
- EF Core מוסיף את הערך הישן לתנאי ה-`WHERE` של ה-`UPDATE`.
- אם השורה השתנתה בינתיים — אף שורה לא מתעדכנת, ו-EF Core זורק
  `DbUpdateConcurrencyException`.
- החריגה נתפסת בשכבת ה-Service (`CreateAsync`, `UpdateAsync`, `CancelAsync`)
  ומוחזרת כ-**409 Conflict** עם הודעה ברורה למשתמש, ונרשמת ללוג ברמת Warning.

---

## זרימת ההזמנה (כפי שהמערכת פועלת בפועל)

1. **ולידציה** — הבקשה נבדקת: יש מושבים, אין מושב כפול, כל המושבים באותה טיסה.
   מושב תפוס או טיסה שהמריאה → 400/409, בלי לגעת בכסף.
2. **פתיחת טרנזקציה** — לפני תפיסת המושבים נפתחת טרנזקציה (`BeginTransactionAsync`),
   כדי שתפיסה, חיוב ואישור יהיו יחידה אטומית אחת.
3. **תפיסת המושבים** — המושבים מסומנים `Booked` ונשמרים ב-`SaveChangesAsync`
   בתוך הטרנזקציה. **כאן מכריע ה-`xmin`:** אם משתמש אחר תפס אחד מהמושבים בין
   הקריאה לשמירה, EF זורק `DbUpdateConcurrencyException`, הטרנזקציה מבוטלת
   (`Rollback`), והלקוח מקבל **409 — ולא חויב בכלל**.
4. **גבייה** — רק אם תפיסת המושבים הצליחה, מבוצעת גבייה דרך `IPaymentService`
   (`MockPaymentService` בפועל; אין סליקה אמיתית), עדיין בתוך אותה טרנזקציה.
5. **כשל גבייה** — אם הגבייה נכשלה, כל הטרנזקציה מבוטלת (`Rollback`), תפיסת
   המושבים מתבטלת מעצמה, המושבים חוזרים ל-`Available`, והלקוח מקבל 400.
6. **אישור** — אם הכול הצליח, הטרנזקציה מאושרת (`Commit`), וההזמנה נכנסת סופית.

**התוצאה:** מי שמפסיד בתחרות על המושב לא משלם — אין תשלום יתום ואין צורך
בהחזר כספי. הצד הלקוח מציג הודעה ברורה כשהוא מקבל 409 ומציע לבחור מושב אחר.

---

## הוראות הרצה מקומית

### דרישות מקדימות

- .NET 9 SDK
- PostgreSQL 16 ומעלה (או Docker)

### הרמת בסיס הנתונים

```bash
docker run --name pg -e POSTGRES_PASSWORD=postgres -p 5432:5432 -d postgres:16
```

### הגדרת סודות

מחרוזת החיבור ומפתח ה-JWT אינם בקוד ואינם ב-repo. בפיתוח הם נשמרים ב-User Secrets.

```bash
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Host=localhost;Port=5432;Database=flightbooking_dev;Username=postgres;Password=postgres" --project FlightBooking.API
dotnet user-secrets set "Jwt:Key" "<מפתח-בן-64-תוים>" --project FlightBooking.API
dotnet user-secrets set "Jwt:Issuer" "FlightBooking" --project FlightBooking.API
dotnet user-secrets set "Jwt:Audience" "FlightBooking.Client" --project FlightBooking.API
```

נתוני הדמו של משתמשים נוצרים ב-seed. ניתן להחליף את המיילים והסיסמאות דרך
המפתחות `Seed:AdminEmail`, `Seed:AdminPassword`, `Seed:CustomerEmail`,
`Seed:CustomerPassword`. אם לא הוגדרה סיסמה, ברירת המחדל היא סיסמת הדמו
שבטבלת משתמשי הדמו.

### הפעלה

```bash
dotnet restore
dotnet run --project FlightBooking.API
```

Swagger: `http://localhost:5069/swagger` (זמין בסביבת Development).

בעליית השרת מתבצעים אוטומטית `MigrateAsync` וטעינת נתוני דמו — שדות תעופה,
טיסות, מושבים ומשתמשים. ה-seed מדלג על עצמו אם כבר קיימים נתונים, כך שהרצה
חוזרת אינה דורסת. אין צורך בהתערבות ידנית בבסיס הנתונים.

### הרצת בדיקות

```bash
dotnet test
```

**49 בדיקות:** בדיקות יחידה ל-`BookingService` ו-`FlightService` (Moq),
בדיקות אינטגרציה ל-`FlightRepository` מול מסד InMemory, ובדיקות תחרות מול
PostgreSQL אמיתי.

בדיקות התחרות (`ConcurrencyTests`) מתחברות ל-PostgreSQL לפי משתנה הסביבה
`FLIGHTBOOKING_TEST_DB`. ללא המשתנה הן מדולגות ולא נכשלות:

```bash
export FLIGHTBOOKING_TEST_DB="Host=localhost;Port=5432;Database=flightbooking_test;Username=postgres;Password=postgres"
dotnet test
```

> הערה: בדיקות אלה יוצרות ובונות מחדש את בסיס הנתונים שמוגדר ב-
> `FLIGHTBOOKING_TEST_DB`, ולכן אין להצביע על בסיס נתונים בשימוש.

---

## משתמשי דמו

| תפקיד | אימייל | סיסמה |
|---|---|---|
| מנהל | admin@flightbooking.local | Password123! |
| לקוח | customer@flightbooking.local | Password123! |

בפריסה מומלץ לעקוף את ברירת המחדל דרך משתני הסביבה `Seed__AdminPassword`
ו-`Seed__CustomerPassword`.

---

## Endpoints

| Method | Path | הרשאה | תיאור |
|---|---|---|---|
| POST | `/api/auth/tokens` | אנונימי | התחברות, מחזיר JWT |
| POST | `/api/users` | אנונימי | הרשמה, מחזיר 201 עם Location |
| GET | `/api/users/me` | מאומת | פרופיל המשתמש המחובר |
| GET | `/api/users/{id}` | מאומת | פרטי משתמש; מנהל או המשתמש עצמו |
| GET | `/api/flights` | אנונימי | חיפוש טיסות עם עימוד |
| GET | `/api/flights/catalog` | אנונימי | קטלוג כל הטיסות עם סינון ועימוד |
| GET | `/api/flights/{id}` | אנונימי | פרטי טיסה |
| GET | `/api/flights/{id}/seats` | אנונימי | מושבי הטיסה וזמינותם |
| GET | `/api/flights/airports` | אנונימי | חיפוש שדות תעופה להשלמה אוטומטית (קוד/שם/עיר) |
| GET | `/api/flights/tags` | מנהל | כל התגיות — למילוי בורר התגיות בטופס יצירת טיסה |
| GET | `/api/flights/tags/public` | אנונימי | כל התגיות — לסינון בדף "כל הטיסות" |
| POST | `/api/flights` | מנהל | יצירת טיסה חדשה (כולל מפת מושבים מלאה) |
| POST | `/api/bookings` | מאומת | יצירת הזמנה, מחזיר 201 עם Location |
| GET | `/api/bookings/{id}` | בעלים או מנהל | פרטי הזמנה |
| GET | `/api/bookings/my` | מאומת | ההזמנות שלי עם עימוד |
| GET | `/api/bookings/all` | מנהל | כל ההזמנות במערכת, עם סינון לפי מייל וקוד הזמנה |
| PUT | `/api/bookings/{id}` | בעלים או מנהל | עדכון הזמנה והחלפת מושבים |
| DELETE | `/api/bookings/{id}` | בעלים או מנהל | ביטול הזמנה, מחזיר 204 |

### פרמטרים של הקטלוג

| פרמטר | טיפוס | ברירת מחדל | תיאור |
|---|---|---|---|
| `pageNumber` | int | 1 | מספר עמוד |
| `pageSize` | int | 10 | גודל עמוד (עד 50) |
| `originCode` | string | — | קוד נמל מוצא (3 אותיות) |
| `destinationCode` | string | — | קוד נמל יעד (3 אותיות) |
| `fromDate` | date | — | מתאריך יציאה (YYYY-MM-DD) |
| `toDate` | date | — | עד תאריך יציאה (YYYY-MM-DD) |
| `includePast` | bool | false | טיסות שהמריאו — מתויג ל-false אלא אם המשתמש מנהל |
| `tags` | string[] | — | שמות תגיות לסינון. ניתן לחזור על הפרמטר; הטיסה חייבת להכיל את **כולן** (AND) |

כל תגובה של טיסה (`FlightResponse`) כוללת שדה `tags` — רשימת שמות התגיות של
הטיסה. יצירת טיסה (`POST /api/flights`) מקבלת `tagIds` אופציונלי; מזהה תגית
שאינו קיים מוחזר כ-400. רשימת התגיות לסינון ולטופס המנהל נשלפת
מ-`GET /api/flights/tags` (מנהל) או `GET /api/flights/tags/public` (ציבורי).

### פרמטרים של השלמת שדות תעופה (`GET /api/flights/airports`)

| פרמטר | טיפוס | ברירת מחדל | תיאור |
|---|---|---|---|
| `search` | string | — | מחרוזת חיפוש. ריק = מחזיר את הנמלים הראשונים לפי קוד |
| `limit` | int | 20 | מספר תוצאות מקסימלי (עד 50; ערך לא חוקי מוחזר ל-20) |

החיפוש מתאים לפי קוד IATA, שם הנמל, העיר או המדינה, וממוין לפי קוד.

### פרמטרים של כל ההזמנות (`GET /api/bookings/all`)

| פרמטר | טיפוס | ברירת מחדל | תיאור |
|---|---|---|---|
| `pageNumber` | int | 1 | מספר עמוד |
| `pageSize` | int | 10 | גודל עמוד (עד 50) |
| `email` | string | — | סינון חלקי לפי מייל הלקוח (עד 120 תווים) |
| `bookingCode` | string | — | סינון לפי קוד הזמנה — התאמה מדויקת (עד 12 תווים) |

endpoint זה מוגן למנהל בלבד: מנהל שאינו מחובר מקבל 401, ומשתמש שאינו מנהל מקבל 403.

---

## הרשאות ובדיקתן בשרת

JWT עם שני תפקידים — `Admin` ו-`Customer`. ההרשאה נאכפת בשרת, לא בצד הלקוח:

- `[Authorize(Roles = "Admin")]` על יצירת טיסה.
- בקונטרולרים מוגני `[Authorize]`, הרשאת בעלים נבדקת ב-Service
  (`if (!isAdmin && booking.UserId != userId)`) וממופה ל-403.
- `includePast` בקטלוג מנוטרל (נאלץ ל-false) עבור משתמש שאינו מנהל.
- הרשמה תמיד יוצרת משתמש בתפקיד `Customer` — התפקיד אינו מגיע מהבקשה.

---

## Middleware

| Middleware | תפקיד |
|---|---|
| `CorrelationIdMiddleware` | מוסיף `X-Correlation-Id` לכל בקשה ותגובה ומכניס אותו ל-scope של הלוג |
| `ErrorHandlingMiddleware` | תופס חריגות לא צפויות ומחזיר ProblemDetails אחיד עם correlationId |
| `ShabbatMiddleware` | חוסם פעילות בשבת ומחזיר 503; כבוי כברירת מחדל ב-Development |

סדר ה-pipeline: CorrelationId → ErrorHandling → Shabbat → CORS → Swagger (בפיתוח)
→ ForwardedHeaders → HttpsRedirection → Authentication → Authorization → Controllers.

שגיאות עסקיות — מושב תפוס, טיסה שהמריאה, תשלום נכשל — אינן עוברות
כ-middleware. הן מוחזרות כ-`Result` מהשכבה העסקית וממופות לסטטוס HTTP
ב-Controller.

---

## לוגים

NLog מוגדר ב-`nlog.config` (נטען אוטומטית), והקוד משתמש ב-`ILogger` הרגיל של .NET.

- Information — כל בקשה נכנסת, עם ה-CorrelationId
- Warning — התנגשות על מושב, ניסיון התחברות שנכשל, תשלום שנדחה
- Error — חריגות שנתפסו

פלט לנתיב `FlightBooking.API/bin/<Configuration>/net9.0/logs/` בקובץ יומי
ובקידוד UTF-8, עם ארכיון של עד 30 קבצים (`maxArchiveFiles`).

סיסמאות, טוקנים ומספרי כרטיסים אינם נרשמים ללוג.

---

## החלטות תכנון

- PostgreSQL ולא SQL Server — תמיכה מובנית ב-`xmin` כ-concurrency token,
  בלי צורך בעמודת `rowversion` נוספת.
- תשלום מדומה — כרטיס המסתיים ב-`0000` נדחה, כל השאר מאושרים.
- תפיסה לפני גבייה — ראו "זרימת ההזמנה": מי שמפסיד בתחרות לא משלם.
- שמות עצם ברבים ופעולות HTTP תקניות, כולל 201 עם Location ו-204 בביטול.
- AutoMapper Profile — המיפוי של טיסות ומושבים מרוכז ב-`MappingProfile`;
  הרכבות של תגובות הזמנה ומשתמש נבנות ידנית ב-Service, כי הן כוללות חישובים
  (למשל `AvailableSeatsCount`, מיזוג סגמנטים, המרת enums למחרוזות) שאינם
  מיפוי שדה-לשדה פשוט.

### קשרי גומלין

המערכת מיישמת את שני סוגי הקשרים:

- **one-to-many** — למשל `AppUser` ← `Booking`, `Flight` ← `Seat`, ו-`Airport` ←
  `Flight` (מוצא ויעד). אלה מוגדרים ב-Fluent API עם `HasOne/WithMany`.
- **many-to-many** — `Flight` ↔ `Tag`: לטיסה יש כמה תגיות, ותגית נמצאת על כמה
  טיסות. הקשר מוגדר ב-`HasMany(...).WithMany(...)` ב-`FlightConfiguration`,
  ו-EF Core יוצר את טבלת הצומת `FlightTags` עם מפתח מורכב `(FlightsId, TagsId)`.

תגיות הן רשימה סגורה שנזרעת ב-seed (למשל "טיסה ישירה", "כבודה כלולה"), המנהל
בוחר מתוכן בעת יצירת טיסה דרך `TagIds`, והלקוח רואה אותן בכל כרטיס טיסה.

התגיות משמשות גם **לסינון בקטלוג** (`GET /api/flights/catalog?tags=...`): ניתן
לחזור על הפרמטר, והטיסה חייבת להכיל את **כל** התגיות שנשלחו (AND). שמות התגיות
נשלפים מהשרת (`GET /api/flights/tags/public`) כדי למלא את בורר הסינון בצד הלקוח.

### זמני הטיסה ו-UTC

כל הזמנים נשמרים ב-UTC. בטופס יצירת הטיסה השדות הם `datetime-local`, כלומר
הדפדפן מפרש אותם לפי שעון מקומי וממיר ל-UTC לפני השליחה. שעת המראה בשעות
הלילה עלולה להזיז את התאריך אחורה ביום בהמרה — ולכן הטופס מציג תצוגה מקדימה
של שני הצדדים (מקומי ו-UTC), ומזהיר כשהתאריך זז. חיפוש הטיסות בדף הבית מתאים
**יום אחד בדיוק**, ולכן טעות של יום בתאריך מחזירה "לא נמצאו טיסות".

### טרנזקציה בתפיסת המושבים

תפיסת המושבים, החיוב ואישור ההזמנה מתבצעים **ביחידה אטומית אחת**: שכבת השירות
פותחת טרנזקציה מפורשת (`BeginTransactionAsync`) לפני שמירת תפיסת המושבים, ורק
אחרי שהחיוב הצליח היא מאשרת אותה (`CommitTransactionAsync`).

הזרימה בפועל ב-`BookingService.CreateAsync`:

1. המושבים מסומנים `Booked` ונשמרים ב-`SaveChangesAsync` **בתוך הטרנזקציה**.
   כאן מכריע ה-`xmin`: אם התנגשות מתגלה, EF זורק `DbUpdateConcurrencyException`,
   ה-`catch` מבצע `RollbackTransactionAsync` ומחזיר 409 — בלי להגיע לחיוב כלל.
2. רק אם תפיסת המושבים הצליחה — מבוצעת גבייה דרך `IPaymentService` **בתוך אותה
   טרנזקציה**.
3. אם הגבייה נכשלה — `RollbackTransactionAsync` מבטל את כל הטרנזקציה, וכך גם
   תפיסת המושבים מתבטלת מעצמה והמושבים חוזרים ל-`Available`. אין צורך בקוד פיצוי
   ידני שעלול להיכשל בעצמו.
4. אם הכול הצליח — `CommitTransactionAsync` מאשר את הטרנזקציה, ורק אז התפיסה
   וההזמנה נכנסות סופית למסד.

ההצדקה לפתיחת טרנזקציה מפורשת היא שהבדיקה העסקית והשמירה חייבות להיות באותה
יחידת עבודה: השהות של המושבים תפוסים והחיוב צריכים להצליח או להיכשל יחד. כך
אין מושב שנתפס בלי תשלום, ואין תשלום שנגבה בלי מושב.

---

## הרצה בענן

המערכת פרוסה גם בענן (Render + PostgreSQL מנוהל), לבדיקה מקצה לקצה בלי
התקנה מקומית. הפריסה מבוססת על ה-`Dockerfile` שבשורש הפרויקט.

משתני הסביבה הנדרשים בפריסה:

- `ConnectionStrings__DefaultConnection` — מחרוזת החיבור ל-PostgreSQL
- `Jwt__Key` — מפתח החתימה של ה-JWT
- `Jwt__Issuer`, `Jwt__Audience` — תואמים לערך שהוגדר בפיתוח
- `Seed__AdminPassword` — סיסמת מנהל (אופציונלי; ברירת מחדל: סיסמת הדמו)
- `Seed__CustomerPassword` — סיסמת לקוח (אופציונלי; ברירת מחדל: סיסמת הדמו)
- `Seed__AdminEmail` — אימייל המנהל (אופציונלי)
- `ASPNETCORE_ENVIRONMENT` — `Production`

---

## צד הלקוח

הממשק נמצא ב-repo נפרד. יש להריץ אותו על `http://localhost:5500` (מוגדר ב-CORS)
או להוסיף את הפורט שלו ל-`Program.cs`. צד הלקוח אינו נבדק — הוא נדרש רק
כהוכחה שהשרת עובד מקצה לקצה, כולל הצגת הודעת 409 כשהוא מוחזר.

בפיתוח, השרת מגיש את תיקיית הלקוח בעצמו (`http://localhost:5069`), כך שאין
צורך ב-Live Server ואין בעיית CORS. חלקים רלוונטיים לתגיות:

- **דף "כל הטיסות"** — בורר תגיות בסינון; סימון כמה תגיות מסנן ל-AND.
- **דף "הוספת טיסה"** (מנהל) — בורר תגיות לשיוך לטיסה חדשה, ותצוגה מקדימה
  של זמני ההמראה בשעון מקומי וב-UTC.
- **כרטיס טיסה** — מציג את תגיות הטיסה כגלולות מתחת לכותרת.

---

## מה לא נכלל

אחסון קבצים, אימות צד שלישי, caching, SignalR ו-CI — בהתאם לדרישות הפרויקט.
