# Two stages: Node builds the static files and nginx serves them. The addresses of Keycloak and of the APIs are not in
# the build: they come from the environment when the container starts (docker-entrypoint.d/40-runtime-config.sh).
FROM node:26.15.1-alpine3.25@sha256:5f34ae846dc28d3666d2929d94301a3cf79ca946c36f467525ee869dfb171e33 AS build
WORKDIR /app
COPY package.json package-lock.json ./
RUN npm ci
COPY . .
RUN npm run build

FROM nginxinc/nginx-unprivileged:1.31.7-alpine-slim@sha256:a8cb0f33d51fa107c96fd2bd3a71aaf564ec131e9d2bdf8700944f0ed8b170d7 AS runtime
COPY nginx.conf /etc/nginx/conf.d/default.conf
COPY config.template.json /etc/nginx/config.template.json
COPY --chmod=755 docker-entrypoint.d/ /docker-entrypoint.d/
COPY --from=build /app/dist /usr/share/nginx/html
# The development addresses do not belong in the image.
USER root
RUN rm /usr/share/nginx/html/config.json
USER nginx
