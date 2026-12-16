# Carsharing (Bishkek)

Senior project: a free-floating carsharing service — users find a car on the map, reserve it,
unlock it from the phone, drive, and end the rental anywhere inside the operating zone.

## Repository layout

```
carsharing/
├── backend/            ASP.NET Core 8 Web API (clean architecture)
│   ├── src/
│   │   ├── Carsharing.Api             controllers, SignalR hubs, Program.cs
│   │   ├── Carsharing.Application     MediatR commands/queries per feature + abstractions
│   │   ├── Carsharing.Domain          entities and business rules: User, Car, Rental, Zone
│   │   └── Carsharing.Infrastructure  EF Core + PostGIS, JWT, S3 storage, car simulator, fakes
│   └── tests/Carsharing.Tests
├── mobile/             Expo (React Native) app for customers
├── admin/              React + Vite web panel for operators
└── docker-compose.yml  PostgreSQL/PostGIS + SeaweedFS (S3-compatible photo storage)
```

## Accounts and verification (step 1)

- **Sign-in** is by phone number + 6-digit SMS code. There are no passwords.
  The API returns a 30-minute JWT access token and a 30-day refresh token.
  Refresh tokens rotate on every use; if an old one is ever reused, all of that user's sessions are ended.
- **Verification:** a new customer enters their name and date of birth, uploads 5 photos
  (ID card front/back, licence front/back, selfie with ID) and sends them for review.
  An operator approves or rejects them in the admin panel. A rejected customer sees the reason and can resubmit.
  Customers must be 21 or older.
- **No real SMS yet.** `LoggingSmsSender` writes the code to the backend log, and in Development
  the code is also returned by the API, so the app and admin panel show it on screen.
- **Operators** are the phone numbers listed in `Admin:PhoneNumbers`
  (`appsettings.Development.json` uses `+996700000001`). Put your own number there.

| Endpoint | Who |
| --- | --- |
| `POST /api/auth/otp/request`, `/otp/verify`, `/refresh`, `/logout` | anyone |
| `GET /api/me`, `PUT /api/me/profile`, `PUT /api/me/documents/{type}`, `POST /api/me/verification` | signed-in customer |
| `GET /api/admin/users`, `GET /api/admin/users/{id}`, `GET …/documents/{type}`, `POST …/approve`, `POST …/reject` | admin |
| `GET /api/cars?lat=&lng=&radius=`, `GET /api/cars/{id}`, `GET /api/zones` | signed-in user |
| `GET /api/admin/cars?status=`, `GET /api/admin/cars/{id}`, `PUT …/service`, `POST …/commands/{Unlock,Lock,EnableEngine,DisableEngine}` | admin |
| `POST /api/rentals`, `GET /api/rentals/active`, `GET /api/rentals`, `GET /api/rentals/{id}`, `POST …/{inspection,drive,park,finish,cancel}` | verified customer |
| `GET /api/admin/rentals?filter=Active\|Completed\|Cancelled\|Unpaid\|All`, `POST /api/admin/rentals/{id}/end`, `…/refund`, `…/charge` | admin |
| `GET /api/me/billing`, `POST /api/me/cards`, `PUT /api/me/cards/{id}/default`, `DELETE /api/me/cards/{id}`, `POST /api/rentals/{id}/pay` | signed-in customer |
| `GET /api/admin/payments?rentalId=&failedOnly=` | admin |
| `POST /api/me/push-devices`, `POST /api/me/push-devices/remove` | signed-in user |
| SignalR hub `/hubs/fleet` (token in `?access_token=`) | signed-in user |

## Cars and the map (step 2)

- **Demo fleet:** in Development the API applies migrations and seeds 25 cars around Bishkek
  (Kia Rio, Camry, BYD Dolphin, …), the operating zone over central Bishkek and two no-parking zones
  (Ala-Too Square, Osh Bazaar). Two cars start in service mode. Controlled by `Fleet:SeedDemoFleet`.
- **Telemetry:** every 5 seconds `TelemetrySyncService` asks `ICarGateway` for each car's position,
  fuel and lock state and stores it in Postgres. Map queries then never wait for the cars.
  A car that stops reporting is marked `Offline` and hidden from customers until it reports again.
- **Nearby search** is a PostGIS query (`ST_DWithin` / `ST_Distance` on a `geography` column with a GiST index):
  only `Available` cars, nearest first.
- **Mobile:** the Map tab shows free cars (colour = class, label = fuel/battery %), the zones,
  and your location; tap a car for its card (model, plate, fuel, range, walking time).
  The list refreshes every 15 s and follows the visible map area.
- **Admin:** the Fleet page shows every car coloured by status, refreshes every 5 s, filters by status,
  and lets an operator lock/unlock, immobilise, and take a car out for service.
- **Maps are free:** MapLibre (mobile: `@maplibre/maplibre-react-native`, admin: `maplibre-gl`) with
  [OpenFreeMap](https://openfreemap.org) OpenStreetMap tiles. No Google account or API key is needed.

## Rentals (step 3)

```
Reserved ──► Inspection ──► Driving ⇄ Parked ──► Completed
   │              │
   └──────────────┴──► Cancelled (by the customer, by an operator, or the reservation expired)
```

| Phase | What happens to the car | Price |
| --- | --- | --- |
| Reserved | hidden from other customers | free for 15 min, then the booking expires |
| Inspection | doors unlocked; the customer checks for damage | free for 7 min, then the parking rate |
| Driving | engine enabled | driving rate (e.g. Economy 12 som/min) |
| Parked | doors locked, engine off | parking rate (e.g. Economy 3 som/min) |
| Completed | locked, immobilised, back on the map | — |

- **Rules:** only verified customers can book, one active rental per customer and per car.
  To unlock, the customer must be within `Rentals:MaxUnlockDistanceMeters` (300 m; turned off in Development).
  A trip can only end inside the operating zone and outside no-parking zones (checked with PostGIS
  against the car's live position), and only if the car locks, i.e. all doors are closed.
- **Prices** are per minute, billed per second, stored in tyiyn. They are set per car class in `Rentals:Rates`
  and copied onto the rental when the car is booked, so a price change never affects a running trip.
- **Race safety:** car and rental `Status` columns are concurrency tokens, and partial unique indexes allow
  only one active rental per car and per customer. When two people book the same car at the same moment,
  one gets it and the other gets "Someone else has just booked this car".
- **Background jobs:** `ReservationExpiryService` frees expired bookings every 15 s. Since step 4 it also
  finishes payments that couldn't be taken at once, and since step 5 it sends the "ends soon" reminders.
- **Simulator:** while a car's engine is on, `SimulatedCarGateway` drives it around central Bishkek at ~30 km/h,
  using fuel and adding to the odometer, so trips show up moving on the maps.
- **Mobile:** Book from the car card, then one panel walks the customer through unlock → drive ⇄ park → end,
  with live timers and the price so far, and a receipt at the end. If the booking expires or an operator
  ends it, the app says so.
- **Admin:** the Rentals page lists active rentals (refreshing every 5 s) and history; an operator can end
  a stuck rental (no zone check). The Fleet car panel shows who is using a car.

## Payments (step 4)

```
Book ──► 300 som deposit held on the main card
End  ──► price taken from the deposit, the rest of the hold released
         price above the deposit ──► charged to the card separately
         bank refuses ──► "Unpaid": the trip ends anyway, but the customer can't book until they pay
Free ending (expired / cancelled in time) ──► deposit released, nothing taken
```

- **Cards:** the customer adds a card in Account → Payment. The number and CVC go to the payment provider,
  which returns a token; we store only the token, brand, last 4 digits and expiry. Up to 5 cards, one is the
  main card. A card paying for the current trip can't be removed. Removed cards are kept for the ledger.
- **Ledger:** every call to the provider (hold, release, capture, charge, refund), successful or refused,
  is a row in `Payments`, never changed afterwards. Operators see it on the admin Payments page.
- **Safety:** the rental's new state is saved before money moves. If the bank times out or the API restarts
  mid-way, the rental stays `Pending` and the background job finishes it. Money calls carry idempotency keys
  (`{rentalId}:capture`, …) so a retry never charges twice, and `PaymentStatus` is a concurrency token so
  only one settlement wins. If two people book the same car, the loser's deposit is released at once.
- **Operators** can refund all or part of a paid trip (with a reason) and retry the card for an unpaid one.
- **Deposit:** `Rentals:DepositSom` (300). Errors that need the customer to act come back as
  `402 Payment Required` with a `code` (`no_card`, `card_expired`, `card_declined`, `unpaid_trip`), so the
  app can send them to the right screen.
- **No real money:** `FakePaymentProvider` stands in for a bank. Test cards (any future expiry, any CVC):

  | Card | What happens |
  | --- | --- |
  | 4242 4242 4242 4242, 5555 5555 5555 4444, 9417 0000 0000 0008 | always works (Visa, Mastercard, Elcart) |
  | 4000 0000 0000 0002 | declined when added |
  | 4000 0000 0000 9995 | added, but has no money: the booking deposit is refused |
  | 4000 0000 0000 0341 | added and the deposit works, but taking the money at the end fails (try debts) |

  A real acquirer (a Kyrgyz bank or a processor with Elcart support) plugs in as another `IPaymentProvider`.
  In production the app should send the card straight to the provider's SDK, so the number never passes
  through our API at all.

## Live updates and push notifications (step 5)

Nothing in the apps has to poll any more to notice changes made elsewhere.

- **Live updates (SignalR, `/hubs/fleet`):** every connection joins its user's group, and admins also join
  the operators group. Events are published by `LiveUpdatesInterceptor`, an EF Core save interceptor, so
  every path that changes a rental, car or account sends them: customer actions, operators, the expiry and
  payment jobs and telemetry. Only changes that were really saved are announced, and a failed publish never
  fails the request.

  | Event | Goes to | The app then… |
  | --- | --- | --- |
  | `rentalChanged` | the customer, operators | reloads the rental, receipt and billing (expired, ended by an operator, payment result) |
  | `rentalCarMoved` | the customer renting the car | moves the car on the map, updates fuel and range |
  | `carStatusChanged` | everyone | reloads the cars on the map (a car was booked or freed) |
  | `carsChanged` | operators | merges positions and states into the fleet map after each telemetry round |
  | `accountChanged` | the customer, operators | reloads the user (approval moves the app to the map) and the verification list |

  Events are hints: the apps reload through the normal API, except positions, which are sent in full.
  Where a rented car is driving goes only to its driver and operators, never to everyone. On reconnect the
  apps reload everything they missed. While the connection is down they fall back to polling as before.
  The admin top bar shows **Live** / **Offline**.
- **Push notifications (Expo):** for things that happen while the app may be closed:

  | When | Notification |
  | --- | --- |
  | 3 min before a free reservation ends (`Rentals:ReminderMinutesBefore`) | "3 min left to reach the car" |
  | The reservation expired | "Reservation expired", deposit released |
  | An operator ended the rental | "An operator ended your rental", with the total |
  | The bank refused the final charge | "Payment failed", with what to pay |
  | An operator refunded money | "Refund issued" |
  | Documents approved / rejected | "You're approved!" / the operator's reason |

  The app registers its Expo push token after sign-in (`POST /api/me/push-devices`) and removes it on
  sign-out. A token belongs to one user at a time, and each user keeps at most 10 phones. Handlers only
  queue a notification. `PushDispatchService` sends the queue in batches of 100 through Expo's push service
  and deletes tokens Expo reports as `DeviceNotRegistered`. Tapping a notification opens the map, or Account
  for payments.
  Set `Push:Provider` to `Log` to write notifications to the backend log instead of sending them.
  To receive them on a phone, give the Expo project an EAS id (`npx eas init` in `mobile/`) and use a
  development build. Expo Go on Android can't receive remote notifications.

## Admin panel: rentals, customers, reports (step 6)

The operator panel now covers the whole business, not just the fleet and verification.

- **Rental detail (`/rentals/:id`, `GET /api/admin/rentals/{id}`):** everything needed to answer "why was I
  charged this?":
  - How the price adds up: inspection, driving and parked time at their rates.
  - A **timeline** of every step: who did it (customer, operator or automatic), when, and where the car was,
    with its mileage.
  - Every payment on the rental.
  - The usual actions: end, charge again, refund.

  The timeline comes from a new `RentalEvents` table, written by the `Rental` methods themselves. Rentals from
  before it get a timeline rebuilt from their timestamps. Clicking a row on the Rentals page opens the rental.
- **Customers (`/customers`, `api/admin/customers`):**
  - Search by name or phone.
  - Filter: verified, waiting for review, owe money, blocked.
  - Sort: newest, most trips, spent most, recently active.
  - The customer page (`/users/:id`) adds trips, money spent and owed, distance, cards and phones, next to
    the documents.
- **Blocking:** an operator can block a customer with a reason the customer sees (`POST .../{id}/block`,
  `.../unblock`).
  - A blocked customer can't book (403 with the reason). A trip in progress can still be finished.
  - The app shows a banner on the map and gets a push notification.
  - Only customers can be blocked, never operators.
- **Reports (`/reports`, `GET /api/admin/reports?from&to`):** any range of days, Bishkek time (UTC+6). A rental
  counts on the day it **ended**.
  - Headline numbers, each compared with the same number of days just before: revenue (paid minus
    refunded), trips, average trip, fleet utilization (time cars spent with a customer), active and new
    customers, and distance.
  - What customers owe right now.
  - Charts: trips and revenue per day, and the hours trips start.
  - Tables: by car class, and per car.
- **CSV export (`GET /api/admin/reports/rentals.csv?from&to`):** one row per rental that ended in the range.
  - Excel opens it with Cyrillic intact (UTF-8 with BOM).
  - Cells that a spreadsheet would run as formulas are neutralised.
- **Demo history:** with `Fleet:SeedDemoHistory` (on in Development), the first start adds 70 demo customers
  (`+996500…`) and about 45 days (`Fleet:DemoHistoryDays`) of past trips, so the reports have data.
  - The trips are built with the real rental and billing rules, so prices, timelines and the payment ledger
    add up.
  - They include cancellations, unpaid trips, refunds and two blocked customers.
  - Live cars are not touched. It runs once.

## Damage reports, fines and trip history (step 7)

- **Damage reports (app):** the rental panel has a **Report damage** button during the inspection, and
  **Report damage or an accident** while driving or parked.
  - The customer picks where the damage is, describes it and adds 1–6 photos (camera or gallery, JPEG/PNG/WEBP/HEIC,
    up to 10 MB each): `POST /api/rentals/{id}/damage` (multipart: `area`, `description`, `photos`).
  - Damage already reported on the car is shown first (`GET /api/rentals/{id}/damage`), so it isn't reported twice.
  - A report made during the inspection is proof the damage was there **before** the trip.
  - Photos are stored privately in SeaweedFS (`damage/{reportId}/…`) and served by `GET /api/damage/{reportId}/photos/{photoId}`
    only to the reporter, operators, and whoever has the car booked while the report is open.
- **Damage reports (admin, `/damage`, `api/admin/damage`):** new reports wait for review.
  - The operator sees the photos and decides: **confirm**, **dismiss** or **mark repaired** (repaired is final), with an
    optional note the customer sees on their receipt. They can also send the car to service.
  - **Who caused it?** Damage found at an inspection points to the previous completed trip in that car; damage reported
    during a trip points to that trip. One click opens a fine for that customer, linked to the report.
- **Fines (`api/admin/fines`, `/fines`):** issued from a customer page, a rental, or a damage report, with a type
  (traffic ticket, parking, cleaning, damage, lost item, other), an amount and a reason the customer sees.
  - The fine is **charged to the main card at once**. If the bank refuses, the customer owes it: like an unpaid trip,
    it blocks booking (402 `unpaid_fine`) until they pay it in Account → Payment (`POST /api/me/fines/{id}/pay`) or an
    operator charges again.
  - Cancelling a paid fine refunds it to the card.
  - Fine money is kept apart from trip money: its ledger rows have a `FineId` and no rental, so revenue stays
    trips only. Reports show **fines collected** separately; customer debt and "owed by customers" include unpaid fines.
  - The customer gets a push notification when a fine is issued or cancelled, and live `fineChanged` /
    `damageChanged` events refresh both apps.
- **Trip history (app, Trips tab):** every booking, newest first, loaded a page at a time (`GET /api/rentals?page&pageSize`).
  Tapping one opens its **receipt** (`GET /api/rentals/{id}/receipt`): how the price adds up, the timeline, every
  payment (deposit holds are shown as such, not charges), damage the customer reported, and fines for the trip.
  The end-of-trip summary links to it too.

## Hardware-free by design

The backend never talks to cars directly — only through `ICarGateway`.
Right now it is implemented by `SimulatedCarGateway` (in-memory cars around central Bishkek).
A real telematics integration (e.g. Teltonika over MQTT) can be added later as another
implementation registered in `Infrastructure/DependencyInjection.cs`.
Payments work the same way through `IPaymentProvider` / `FakePaymentProvider`.

## Running locally

Prerequisites: .NET 8 SDK, Node.js, Docker Desktop.

```powershell
# 1. Database and file storage
docker compose up -d

# 2. Backend (http://localhost:5080, Swagger at /swagger)
cd backend
# (in Development, migrations are applied and the demo fleet and trip history are seeded on startup)
dotnet run --project src/Carsharing.Api

# 3. Admin panel (http://localhost:5173)
cd admin
npm run dev

# 4. Mobile app
cd mobile
copy .env.example .env   # then put your PC's LAN IP in it
npx expo start
```

The map (MapLibre), camera and location modules need a **development build**
(`npx expo run:android` or `npx eas-cli@latest build --profile development`), not Expo Go.

Local service ports: Postgres `5433`, S3 storage `9000`.

Document photos are stored in SeaweedFS rather than MinIO: MinIO no longer publishes free Docker images.
The backend uses the standard S3 protocol, so any S3-compatible store (AWS S3, Cloudflare R2, …)
works by changing the `Storage` settings.

Run the tests with `dotnet test backend/Carsharing.sln`.

## Roadmap

1. ✅ Auth (phone + SMS code), profile, document upload, admin verification
2. ✅ Cars, zones, map of available cars, admin fleet map
3. ✅ Rental state machine: reserve → inspection → driving ⇄ parked → completed
4. ✅ Pricing and billing (fake payments)
5. ✅ Real-time updates (SignalR), push notifications
6. ✅ Admin panel: rentals, customers, reports
7. ✅ Fines, damage reports, trip history
