set -e
cd "$(dirname "$0")"
dotnet new sln -n Platform --format slnx 2>&1 | tail -1
dotnet new webapi -n Platform.Api --use-controllers --no-openapi -o src/Platform.Api 2>&1 | tail -1
dotnet new worker -n Platform.Worker -o src/Platform.Worker 2>&1 | tail -1
for n in SharedKernel Persistence Modules.Identity Modules.Users Modules.Catalog Modules.Projects Modules.Workflow Modules.Assignments Modules.Deliverables Modules.Files Modules.Chat Modules.Ratings Modules.Notifications Modules.Audit; do
  dotnet new classlib -n Platform.$n -o src/Platform.$n 2>&1 | tail -1
done
for n in Unit Integration Architecture; do
  dotnet new xunit -n Platform.${n}Tests -o tests/Platform.${n}Tests 2>&1 | tail -1
done
cat src/Platform.Api/Platform.Api.csproj tests/Platform.UnitTests/Platform.UnitTests.csproj
ls src/Platform.Api
