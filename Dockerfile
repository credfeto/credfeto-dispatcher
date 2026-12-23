# ICU source: Microsoft.Data.SqlClient refuses invariant globalization, and distroless cc ships no ICU
FROM docker.io/library/debian:trixie-slim@sha256:faa19aad47c2bab02ff384beff2e98af8a452d6a089015a639b502e123d48979 AS icu

RUN apt-get update \
    && apt-get install -y --no-install-recommends libicu76=76.1-4 \
    && mkdir /icu \
    && cp -a /usr/lib/*-linux-gnu/libicu*.so.76* /icu/ \
    && rm -rf /var/lib/apt/lists/*

FROM gcr.io/distroless/cc-debian13@sha256:d3060f1f46d2e4b2e11b5dfc1244df4402ec9f3e3cc2ecca5eae6bd1ee76890a

# ICU from the trixie stage (same Debian release as the base, so same glibc and libstdc++)
COPY --from=icu /icu/ /usr/lib/

WORKDIR /usr/src/app

# Bundle App Source
COPY Credfeto.Dispatcher.Server .
COPY appsettings.json .

# Keep the uid/gid used by earlier images so existing volumes stay writable
USER 1654:1654

# Fail the image build, not production, if the binary cannot start in this runtime base
# (glibc, ICU, OpenSSL or DI problems). Exec form: the distroless image has no shell.
RUN [ "/usr/src/app/Credfeto.Dispatcher.Server", "--self-test" ]

EXPOSE 8080
EXPOSE 8081
ENTRYPOINT [ "/usr/src/app/Credfeto.Dispatcher.Server" ]

# Perform a healthcheck.  note that ECS ignores this, so this is for local development
HEALTHCHECK --interval=5s --timeout=2s --retries=3 --start-period=5s CMD [ "/usr/src/app/Credfeto.Dispatcher.Server", "--health-check", "http://127.0.0.1:8080/ping?source=docker" ]
