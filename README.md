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
dotnet ef database update -p src/Carsharing.Infrastructure -s src/Carsharing.Api
dotnet run --project src/Carsharing.Api

# 3. Admin panel (http://localhost:5173)
cd admin
npm run dev

# 4. Mobile app
cd mobile
copy .env.example .env   # then put your PC's LAN IP in it
npx expo start
```

`react-native-maps`, the camera and location modules need a **development build**
(`npx expo run:android` or `npx eas-cli@latest build --profile development`), not Expo Go.

Local service ports: Postgres `5433`, S3 storage `9000`.

Document photos are stored in SeaweedFS rather than MinIO: MinIO no longer publishes free Docker images.
The backend uses the standard S3 protocol, so any S3-compatible store (AWS S3, Cloudflare R2, …)
works by changing the `Storage` settings.

Run the tests with `dotnet test backend/Carsharing.sln`.

## Roadmap

1. ✅ Auth (phone + SMS code), profile, document upload, admin verification
2. Cars, zones, map of available cars
3. Rental state machine: reserve → inspection → driving → parked → completed
4. Pricing and billing (fake payments)
5. Real-time updates (SignalR), push notifications
6. Admin panel: fleet map, users, rentals
7. Fines, damage reports, trip history
