# ==============================================================================
# XPay Angular 20 Multi-Stage Dockerfile
# ==============================================================================
# Arguments:
#   APP_NAME: Name of the frontend folder (e.g. alltech-checkout, alltech-admin)
#   NGINX_CONF: nginx site config to use (default nginx.conf; checkout uses nginx.checkout.conf)
# ==============================================================================

# Stage 1: Build Angular application
FROM node:22-alpine AS build
ARG APP_NAME=alltech-checkout
WORKDIR /src

# Copy package descriptors and install dependencies
COPY ${APP_NAME}/package*.json ./
RUN npm install --legacy-peer-deps

# Copy source code and build production artifact
COPY ${APP_NAME}/ ./
RUN npm run build -- --configuration production

# Stage 2: Serve with Nginx Alpine
FROM nginx:alpine AS runtime
ARG APP_NAME=alltech-checkout
ARG NGINX_CONF=nginx.conf

# Remove default nginx static assets
RUN rm -rf /usr/share/nginx/html/*

# Copy built browser bundle from build stage
COPY --from=build /src/dist/${APP_NAME}/browser /usr/share/nginx/html
COPY ${NGINX_CONF} /etc/nginx/conf.d/default.conf

EXPOSE 80
CMD ["nginx", "-g", "daemon off;"]
