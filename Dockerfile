# syntax=docker/dockerfile:1

# One file for all five services: docker build --build-arg SERVICE=gateway .
# They share one build stage, so shared code is compiled once.
FROM --platform=$BUILDPLATFORM mcr.microsoft.com/dotnet/sdk:10.0.405-noble AS build
ARG TARGETARCH
WORKDIR /repo
COPY . .
RUN --mount=type=cache,target=/root/.nuget/packages <<'SCRIPT'
set -eu
publish() {
  # For one platform only: the Kafka library alone brings over 100 MB for the others.
  dotnet publish "src/$2" --configuration Release --arch "$TARGETARCH" --no-self-contained --output "/out/$1"
  # A fixed name, because an entry point cannot contain a build argument.
  mv "/out/$1/HelloWorld.$(basename "$2")" "/out/$1/service"
}
publish gateway Gateway
publish command-service CommandService/CommandService.Api
publish query-api ReadSide/ReadSide.QueryApi
publish projector ReadSide/ReadSide.Projector
publish notification-service NotificationService
SCRIPT

# Has no shell or package manager, and does not run as root. "extra" adds the Unicode library. Without it,
# normalizing text silently does nothing.
FROM mcr.microsoft.com/dotnet/aspnet:10.0.16-noble-chiseled-extra
ARG SERVICE
WORKDIR /app
COPY --from=build /out/${SERVICE} .

# The debugging interface needs a writable disk, and these containers have none.
ENV DOTNET_EnableDiagnostics=0
EXPOSE 8080
# Already the default of this base image. Stated here so that another base cannot bring root back.
USER $APP_UID
HEALTHCHECK --interval=10s --timeout=5s --retries=3 --start-period=30s --start-interval=1s CMD ["/app/service", "healthcheck"]
ENTRYPOINT ["/app/service"]
