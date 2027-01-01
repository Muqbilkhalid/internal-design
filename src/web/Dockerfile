# FOR THE FUTURE CLOUD DEPLOYMENT ONLY (never built here: no Docker on the dev server).
# Build context: src/web   ->   docker build -t platform-web -f Dockerfile .
FROM node:22-alpine AS build
WORKDIR /app
COPY package.json package-lock.json ./
RUN npm ci --no-audit --no-fund
COPY . .
# Same-origin build: the API is reached at /api on the page's own origin (nginx proxies it).
ENV VITE_API_BASE_URL=""
# p13 (CR-5): public Google web client id from the build (compose: GOOGLE_CLIENT_ID_WEB); empty = button hidden.
ARG VITE_GOOGLE_CLIENT_ID=""
ENV VITE_GOOGLE_CLIENT_ID=$VITE_GOOGLE_CLIENT_ID
RUN npm run build

# Non-root nginx (uid 101) on port 8080. The root filesystem can be read-only (compose gives it tmpfs for caches).
FROM nginxinc/nginx-unprivileged:1.27-alpine AS final
COPY nginx.conf /etc/nginx/conf.d/default.conf
COPY security-headers.conf /etc/nginx/snippets/security-headers.conf
COPY --from=build /app/dist /usr/share/nginx/html
EXPOSE 8080
