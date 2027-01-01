# syntax=docker/dockerfile:1
# Multi-stage build: compile on the .NET SDK image, run on the smaller aspnet runtime.
# The aspnet:11.0 image already runs as a non-root user and listens on port 8080
# (ASPNETCORE_HTTP_PORTS=8080) — no extra hardening needed for a basic deploy.
FROM mcr.microsoft.com/dotnet/sdk:11.0 AS build
WORKDIR /src

# Restore first (cached layer): only the csproj invalidates it, so code edits reuse the cache.
# NuGet's packages live in BuildKit cache mounts (Docker 23+, Podman 4+), which outlive the layers: the
# publish below finds them there, and a changed manifest downloads only what changed.
# With what restore reads beside it: nuget.config (a private feed, source mapping), Directory.*.props, global.json.
# Each is a pattern, so one the project does not have copies nothing instead of failing the build.
COPY ["Company.RaskServer.csproj", "[Nn]u[Gg]et.[Cc]onfig", "Directory.*", "global.json*", "./"]
RUN --mount=type=cache,id=rask-nuget,target=/root/.nuget/packages \
    dotnet restore
COPY . .
# The publish restores again: a no-op while the cache holds the packages, a download only if the builder pruned
# them. The Tailwind CLI the stylesheet compiles with, and tsgo for scoped TypeScript, are cached the same way, once
# per version: a deploy then never reaches GitHub or npm for them. An app that
# references Rask.Pdf prints with the pinned Chrome for Testing headless shell: the publish fetches it into the
# /chrome cache mount once per pin, after checking its SHA-256, and copies this pin's shell to /chrome-shell —
# inside this RUN, because a cache mount is not part of the image. For any other app the folder stays empty
# and costs nothing.
# Compiled ahead of time (ReadyToRun) for the processor this image is built for, so the app starts, and answers its first
# pages, without compiling them first. The compiler is a package of its own (microsoft.netcore.app.crossgen2), fetched
# from nuget.org once; delete the line that asks for it to publish faster and start slower.
RUN --mount=type=cache,id=rask-nuget,target=/root/.nuget/packages \
    --mount=type=cache,id=rask-tailwind,target=/root/.rask/tailwind \
    --mount=type=cache,id=rask-typescript,target=/root/.rask/typescript \
    --mount=type=cache,id=rask-chrome,target=/chrome,sharing=locked \
    dotnet publish "Company.RaskServer.csproj" -c Release -o /app \
      -p:PublishReadyToRun=true --use-current-runtime --self-contained false \
      -p:RaskPdfChromiumCache=/chrome -p:RaskPdfChromiumCopyTo=/chrome-shell \
 && mkdir -p /chrome-shell

FROM mcr.microsoft.com/dotnet/aspnet:11.0
WORKDIR /app
COPY --from=build /chrome-shell /opt/rask/chrome

# rask:if data
# The replicator binary Program.cs drives when Rask__Litestream__ReplicaUrl is set (see https://rask.sh/docs/guides/sqlite/).
COPY --from=litestream/litestream:0.5.22 /usr/local/bin/litestream /usr/local/bin/litestream


# rask:end
# Where the app keeps its files: a directory its non-root user ($APP_UID) may write to, which /app is not. Give it a volume
# (`docker run -v myapp-data:/data`, as `rask deploy` does): what is written into the container itself is gone with it.
USER root
RUN mkdir -p /data && chown $APP_UID:$APP_UID /data
# rask:if data
ENV Rask__ConnectionStrings__App="Data Source=/data/app.db"
# The mails of an app with no mail server set (Rask:Mail:Smtp), each a file.
ENV Rask__Mail__PickupDirectory=/data/mail-pickup
# rask:end
ENV Rask__ConnectionStrings__Logs="Data Source=/data/logs.db"
# Rask.Pdf's browser, only when the app has one: the libraries the headless shell links against and fonts with
# every Latin, Greek and Cyrillic letter (the app's own web fonts come with its stylesheet). About 220 MB more,
# most of it the GPU stack libgbm1 drags in; an app without Rask.Pdf skips the step.
RUN if [ -f /opt/rask/chrome/chrome-headless-shell ]; then \
      apt-get update \
      && apt-get install -y --no-install-recommends libglib2.0-0t64 libnspr4 libnss3 libatk1.0-0t64 libatk-bridge2.0-0t64 libatspi2.0-0t64 \
           libdbus-1-3 libx11-6 libxcb1 libxcomposite1 libxdamage1 libxext6 libxfixes3 libxrandr2 libgbm1 libexpat1 \
           libxkbcommon0 libasound2t64 fonts-dejavu-core fonts-liberation \
      && rm -rf /var/lib/apt/lists/*; \
    fi
# Chromium's sandbox needs user namespaces, which a host on Ubuntu 24.04 or later refuses a container (AppArmor), so
# the browser runs without it here. It only ever prints the app's own pages, its network held to the app's origin and
# its scripts off. On a host without that restriction you may delete this line; `rask dev` keeps the sandbox on.
ENV Rask__Pdf__NoSandbox=true
USER $APP_UID
# The app last: everything above changes only with the PDF browser's pin, so a code edit reuses those layers —
# the system libraries are not installed again on every deploy.
COPY --from=build /app .

EXPOSE 8080
# The app calls UseHttpsRedirection(); inside the container no HTTPS port is configured,
# so it no-ops. Terminate TLS at your reverse proxy / ingress and forward plain HTTP to 8080.
ENTRYPOINT ["dotnet", "Company.RaskServer.dll"]
