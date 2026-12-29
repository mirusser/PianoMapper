# Pianoer.Server with everything image and PDF import needs, for the VM of ../../home. The build context is the output of
# `make publish-release`. The browser app itself is not in it: S3 and CloudFront serve that.
FROM mcr.microsoft.com/dotnet/aspnet:11.0-resolute AS tools

# The same versions and checksums as in scripts/run-web.sh; scripts/tests/test_deploy_aws.py compares them.
ARG audiveris_version="5.10.2"
ARG audiveris_sha256="cadb9fafc0be228718c2fbef2e802e04787241150398714251b00c51e31b5198"
ARG pdfbox_version="3.0.8"
ARG jbig2_version="3.0.5"
ARG pdfbox_sha512="768847238f683568507bf73570a2b6fedcbe58b25c7b4f97fba536ba110b290fe96ba065aed58629d41fb94857d76bc1978c2f31d294b553c69f287f71ee9600"
ARG jbig2_sha512="c527df3dbe7069314c683f5ede8b01af21932bb5c7f413c13b4f5b60162e48ab779f074c636598705b52546387ad19414f81541fadabfcaeed13ce7eb3d23e8b"
ARG tessdata_version="4.1.0"
ARG tessdata_sha256="daa0c97d651c19fba3b25e81317cd697e9908c8208090c94c3905381c23fc047"

ADD https://github.com/Audiveris/audiveris/releases/download/${audiveris_version}/Audiveris-${audiveris_version}-ubuntu24.04-x86_64.deb /download/audiveris.deb
ADD https://repo.maven.apache.org/maven2/org/apache/pdfbox/pdfbox-app/${pdfbox_version}/pdfbox-app-${pdfbox_version}.jar /tools/pdfbox/pdfbox-app.jar
ADD https://repo.maven.apache.org/maven2/org/apache/pdfbox/jbig2-imageio/${jbig2_version}/jbig2-imageio-${jbig2_version}.jar /tools/pdfbox/jbig2-imageio.jar
ADD https://github.com/tesseract-ocr/tessdata/raw/${tessdata_version}/eng.traineddata /tools/tessdata/eng.traineddata

RUN echo "${audiveris_sha256}  /download/audiveris.deb" | sha256sum --check \
    && echo "${tessdata_sha256}  /tools/tessdata/eng.traineddata" | sha256sum --check \
    && echo "${pdfbox_sha512}  /tools/pdfbox/pdfbox-app.jar" | sha512sum --check \
    && echo "${jbig2_sha512}  /tools/pdfbox/jbig2-imageio.jar" | sha512sum --check \
    && dpkg-deb --extract /download/audiveris.deb /tools \
    && chmod -R a+rX /tools

FROM mcr.microsoft.com/dotnet/aspnet:11.0-resolute
# Audiveris does not start without a font.
RUN apt-get update && apt-get install --yes --no-install-recommends fontconfig fonts-dejavu-core && rm -rf /var/lib/apt/lists/*
COPY --from=tools /tools /
ENV Omr__AudiverisExecutable=/opt/audiveris/bin/Audiveris \
    Omr__JavaExecutable=/opt/audiveris/lib/runtime/bin/java \
    Omr__PdfRendererClassPath=/pdfbox/pdfbox-app.jar:/pdfbox/jbig2-imageio.jar \
    TESSDATA_PREFIX=/tessdata
# Learners bring their own OpenRouter key. /keys and the database are on the VM's disk: see ../../home/setup-vm.sh.
ENV AiScoreReview__Enabled=true \
    AiScoreReview__Model=openai/gpt-6.1-sol \
    AiScoreReview__KeyDirectory=/keys \
    ConnectionStrings__PianoMapper="Host=127.0.0.1;Database=pianomapper;Username=pianomapper"
# CloudFront ends the HTTPS connection and says so in a header of its own.
ENV ASPNETCORE_FORWARDEDHEADERS_ENABLED=true \
    ForwardedHeaders__ForwardedHeaders="XForwardedHost, XForwardedProto" \
    ForwardedHeaders__ForwardedProtoHeaderName=CloudFront-Forwarded-Proto
# Visitors share the server, so an import ends when it takes too long or needs too much memory. The time is for all its
# readings together, and one of them may need all of it. A PDF and an image can run at once: that is up to three readings,
# which take up to 300 MB each on top of their limit. A new version waits as long as an import may take before it takes over,
# so that imports that are running may finish.
ENV ScoreImports__TimeLimitSeconds=300 \
    Omr__TimeoutSeconds=300 \
    Omr__MemoryLimitMegabytes=1024 \
    ASPNETCORE_SHUTDOWNTIMEOUTSECONDS=300
COPY . /app
WORKDIR /app
USER $APP_UID
ENTRYPOINT ["dotnet", "Pianoer.Server.dll"]
