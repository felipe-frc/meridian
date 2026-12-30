# syntax=docker/dockerfile:1

FROM node:24-alpine AS build
WORKDIR /workspace/frontend

COPY frontend/package.json frontend/package-lock.json ./
RUN npm ci

COPY frontend/ ./
COPY backend/src/Aurora.Application/Observatory/Data/world-countries.json /workspace/backend/src/Aurora.Application/Observatory/Data/world-countries.json

ARG VITE_PLATFORM_API_URL=http://localhost:8080
ENV VITE_PLATFORM_API_URL=${VITE_PLATFORM_API_URL}
RUN npm run build

FROM nginxinc/nginx-unprivileged:1.31-alpine AS runtime
ARG VITE_PLATFORM_API_URL=http://localhost:8080
COPY frontend/nginx.conf /etc/nginx/conf.d/default.conf
RUN API_ORIGIN=$(printf '%s' "$VITE_PLATFORM_API_URL" | sed -nE 's#^(https?://[^/]+).*#\1#p') \
 && if [ -n "$API_ORIGIN" ] && [ "$API_ORIGIN" != "http://localhost:8080" ] && [ "$API_ORIGIN" != "http://127.0.0.1:8080" ]; then \
      sed -i "s#http://127.0.0.1:8080#http://127.0.0.1:8080 ${API_ORIGIN}#g" /etc/nginx/conf.d/default.conf; \
    fi
COPY --from=build /workspace/frontend/dist /usr/share/nginx/html

USER 101
EXPOSE 8080
