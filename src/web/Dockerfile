# FOR THE FUTURE CLOUD DEPLOYMENT ONLY. Local development and tests run without Docker (no Docker on the dev server).
# Build context: src/web   ->   docker build -t platform-web -f Dockerfile .
FROM node:22-alpine AS build
WORKDIR /app
COPY package.json package-lock.json ./
RUN npm ci --no-audit --no-fund
COPY . .
# Same-origin build: the API is reached at /api on the page's own origin (nginx proxies it).
ENV VITE_API_BASE_URL=""
RUN npm run build

FROM nginx:1.27-alpine AS final
COPY nginx.conf /etc/nginx/conf.d/default.conf
COPY --from=build /app/dist /usr/share/nginx/html
EXPOSE 80
