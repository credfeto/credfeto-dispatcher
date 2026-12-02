FROM mcr.microsoft.com/dotnet/runtime-deps:11.0-resolute-chiseled-extra@sha256:511cb28cc66a44f7dcc6a12e9d49e6d4373f9a6ad29720074d4ab2be06a693ed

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
