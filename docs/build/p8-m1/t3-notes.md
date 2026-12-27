# p8 M1 t3: re-export openapi.json

## What already existed
- Export: `OpenApiDocumentTests` (`src/api/tests/Platform.IntegrationTests`) fetches `/openapi/v1.json` from the test host and writes
  `docs/api/openapi.json` (or the path in env `OPENAPI_OUT`). No running dev API is needed.
- Enums: a schema transformer in `Platform.Api/Program.cs` (~line 76) writes them as strings for `CatalogServiceDto` / `PublicCatalogServiceDto`
  (`type` Design|Implementation, `designRequirement` None|Required|Optional) and `TimelineEventDto.kind` (STATUS|ASSIGNMENT).
  Nothing new was needed.

## How to re-export
`dotnet test src/api/tests/Platform.IntegrationTests --filter "FullyQualifiedName~OpenApiDocumentTests"`, then copy `docs/api/openapi.json` to
`src/web/openapi.json` and run `npm run api:gen` in `src/web`.

## Result (2026-12-23)
- Test passed (1/1). The re-exported `docs/api/openapi.json` is **identical to the committed file** (`git diff` empty): no operations removed or changed.
  The committed file was already generated after P5 M6; the hand-edited enums are now produced by the transformer.
- Enums checked in the file: 5 `enum` entries, all generated: catalog type (2: admin + public DTO), designRequirement (2), timeline kind (1).
- OpenAPI is off in Production only (t2); the test host runs as Development, so the export still works.

## Found: `src/web/openapi.json` is stale
It differs from `docs/api/openapi.json` (missing `projectId` on a notification/chat schema, around line 10960). I could not copy the file
(the copy command was refused in this run). **Open:** copy `docs/api/openapi.json` over `src/web/openapi.json`, then `npm run api:gen`
(regenerates `src/web/src/api/generated/schema.d.ts`) and `tsc`. Whoever runs the web-types step should do it.

## Tests
Only `OpenApiDocumentTests` was run (passed). No dev server or browser was started.
