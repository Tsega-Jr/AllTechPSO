# ==============================================================================
# XPay .NET 9 Modular Monolith Multi-Stage Dockerfile
# ==============================================================================
# Arguments:
#   MODULE_PATH: relative path to the API project directory
#   MODULE_NAME: name of the project file and assembly
# ==============================================================================

# Stage 1: Build & Restore
FROM mcr.microsoft.com/dotnet/sdk:9.0 AS build
ARG MODULE_PATH=src/Modules/Payment/Payment.Api
ARG MODULE_NAME=Payment.Api
WORKDIR /src

# Copy solution file
COPY XPay.slnx ./

# Copy Shared Kernel
COPY src/Shared/AllTech.Shared/*.csproj src/Shared/AllTech.Shared/

# Copy Identity Module project files
COPY src/Modules/Identity/Identity.Api/*.csproj src/Modules/Identity/Identity.Api/
COPY src/Modules/Identity/Identity.Implementation/*.csproj src/Modules/Identity/Identity.Implementation/
COPY src/Modules/Identity/Identity.Infrastructure/*.csproj src/Modules/Identity/Identity.Infrastructure/

# Copy Merchant Module project files
COPY src/Modules/Merchant/Merchant.Api/*.csproj src/Modules/Merchant/Merchant.Api/
COPY src/Modules/Merchant/Merchant.Implementation/*.csproj src/Modules/Merchant/Merchant.Implementation/
COPY src/Modules/Merchant/Merchant.Infrastructure/*.csproj src/Modules/Merchant/Merchant.Infrastructure/

# Copy Admin Module project files
COPY src/Modules/Admin/Admin.Api/*.csproj src/Modules/Admin/Admin.Api/
COPY src/Modules/Admin/Admin.Implementation/*.csproj src/Modules/Admin/Admin.Implementation/
COPY src/Modules/Admin/Admin.Infrastructure/*.csproj src/Modules/Admin/Admin.Infrastructure/

# Copy Payment Module project files
COPY src/Modules/Payment/Payment.Api/*.csproj src/Modules/Payment/Payment.Api/
COPY src/Modules/Payment/Payment.Implementation/*.csproj src/Modules/Payment/Payment.Implementation/
COPY src/Modules/Payment/Payment.Infrastructure/*.csproj src/Modules/Payment/Payment.Infrastructure/

# Copy WebGateway
COPY src/Gateways/WebGateway/*.csproj src/Gateways/WebGateway/

# Restore dependencies for target project
RUN dotnet restore ${MODULE_PATH}/${MODULE_NAME}.csproj

# Copy all source code
COPY src/ ./src/

# Build and publish release binaries
WORKDIR /src/${MODULE_PATH}
RUN dotnet publish ${MODULE_NAME}.csproj -c Release -o /app/publish --no-restore /p:UseAppHost=false

# Stage 2: Minimal Runtime
FROM mcr.microsoft.com/dotnet/aspnet:9.0 AS runtime
ARG MODULE_NAME=Payment.Api
WORKDIR /app

# Copy published output
COPY --from=build /app/publish ./

# Configuration defaults
ENV ASPNETCORE_URLS=http://+:80
ENV ASPNETCORE_ENVIRONMENT=Development
ENV MODULE_DLL=${MODULE_NAME}.dll

EXPOSE 80

# Execute entrypoint using exec for signal handling
ENTRYPOINT ["sh", "-c", "exec dotnet \"$MODULE_DLL\""]
