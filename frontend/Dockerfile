# Local full-stack development image (INF-01). Not a production image: no CDN/versioned
# asset strategy, no non-root user hardening beyond the nginx:alpine defaults. Production
# containerisation is a separate, later deployment task.
#
# `VITE_API_BASE_URL` is deliberately left unset at build time (see frontend/.env.example):
# the built app makes same-origin requests and Nginx below proxies /api, /openapi, /health
# and /scalar to the api container, exactly mirroring "Nginx serves both in production"
# (see README.md "Local Development").

FROM node:24.18.1-alpine AS build
WORKDIR /app

COPY package.json package-lock.json ./
RUN npm ci

COPY . .
RUN npm run build

FROM nginx:1.27-alpine AS runtime

COPY --from=build /app/dist /usr/share/nginx/html
COPY nginx.conf /etc/nginx/conf.d/default.conf

# wget is the busybox tool already present in nginx:alpine; no extra package needed.
HEALTHCHECK --interval=10s --timeout=5s --start-period=10s --retries=5 \
    CMD wget --quiet --spider http://localhost/healthz || exit 1
