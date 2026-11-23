FROM python:3.12-slim
ENV PYTHONDONTWRITEBYTECODE=1 PYTHONUNBUFFERED=1
WORKDIR /app
COPY requirements.txt .
RUN pip install --no-cache-dir -r requirements.txt \
    && mkdir /data \
    && chown 10001:10001 /data
COPY server.py serve.py ./
ENV DEADLOCK_STEAM_AUTH_DATABASE=/data/steam-auth.sqlite3 PORT=8080
USER 10001:10001
EXPOSE 8080
CMD ["python", "serve.py"]
