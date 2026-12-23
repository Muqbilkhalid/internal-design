# API (ASP.NET Core, .NET 10)

Scaffolded in p2 M2 by the backend developer. Layout follows `docs/architecture/coding-standards.md` §2.1, under
this folder:

```
src/api/
  Platform.slnx  global.json  Directory.Build.props  Directory.Packages.props
  src/Platform.Api/  src/Platform.Worker/  src/Platform.Modules.<Module>/
  src/Platform.SharedKernel/  src/Platform.Persistence/
  tests/Platform.UnitTests/  tests/Platform.IntegrationTests/  tests/Platform.ArchitectureTests/
```

Build and test only through `scripts/build.ps1` and `scripts/test.ps1` (repo root). Integration tests carry
`[Trait("Category","Integration")]`.

## B3 endpoints (p6 M1: delivery and hand-over)

All under `/api/v1`; details and error codes in `docs/api/openapi.json` and `docs/build/p6-m1-verification.md`. No new configuration and no schema change (the tables exist since the initial schema; deliverable files use upload purpose `DELIVERABLE`).

| Route | Who | Transition |
|---|---|---|
| `POST services/{id}/actions/accept` (on a hand-over offer) | freelancer | T-08 (1st acceptance) |
| `POST services/{id}/actions/approve-handover`, `decline-handover` | client | T-09, T-10 |
| `POST client/handovers/approve` `{serviceIds}` (max 50) | client | T-09 in batch, one result per service |
| `POST services/{id}/actions/ask`, `reply`; `GET services/{id}/info-requests` | freelancer, client | T-11, T-12 |
| `POST services/{id}/deliverables`, `DELETE services/{id}/deliverables/{itemId}`, `GET services/{id}/deliveries` | freelancer (add, remove); all (read, shaped by role) | draft round |
| `POST services/{id}/actions/deliver` | freelancer | T-13, T-15 |
| `POST services/{id}/actions/request-revision`, `accept-delivery` | client | T-14, T-16 (then T-06/T-07 on linked services) |
| `POST admin/services/{id}/revisions` `{count 1-5, reason}` | admin | audited `EXTRA_REVISIONS_GRANTED` |
| `POST services/{id}/rating`; `GET admin/ratings`, `admin/services/{id}/rating`; `POST admin/ratings/{id}/hide-comment` | client; admins only | ratings (never shown to freelancers) |
