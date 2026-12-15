FROM composer:2 AS composer
FROM php:8.4-cli-bookworm
COPY --from=composer /usr/bin/composer /usr/local/bin/composer
RUN apt-get update && apt-get install -y --no-install-recommends unzip \
    && apt-get clean && rm -rf /var/lib/apt/lists/*
WORKDIR /app
COPY composer.json composer.lock ./
RUN COMPOSER_ALLOW_SUPERUSER=1 composer install --no-interaction --no-progress --prefer-dist
COPY . .
RUN mkdir -p bootstrap/cache storage/framework/views storage/logs /data
ENV BILLING_DB=/data/billing.sqlite
CMD ["php", "-S", "0.0.0.0:8090", "public/index.php"]
