FROM mcr.microsoft.com/dotnet/runtime-deps:11.0-resolute-chiseled-extra@sha256:f1d332168cb99b8c15449961c44b9336f76784ac6410cc19f772757f25f64f6d

WORKDIR /usr/src/app

# Bundle App Source
COPY Credfeto.Dispatcher.Server .
COPY appsettings.json .

# Fail the image build, not production, if the binary cannot start in this runtime base
# (glibc, ICU, OpenSSL or DI problems). Exec form: the chiseled image has no shell.
RUN [ "/usr/src/app/Credfeto.Dispatcher.Server", "--self-test" ]

EXPOSE 8080
EXPOSE 8081
ENTRYPOINT [ "/usr/src/app/Credfeto.Dispatcher.Server" ]

# Perform a healthcheck.  note that ECS ignores this, so this is for local development
HEALTHCHECK --interval=5s --timeout=2s --retries=3 --start-period=5s CMD [ "/usr/src/app/Credfeto.Dispatcher.Server", "--health-check", "http://127.0.0.1:8080/ping?source=docker" ]
