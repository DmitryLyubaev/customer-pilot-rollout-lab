<?php

declare(strict_types=1);

namespace BillingSim;

use PDO;

final class Store
{
    private PDO $db;

    public function __construct()
    {
        $this->db = new PDO('sqlite:'.(getenv('BILLING_DB') ?: '/data/billing.sqlite'));
        $this->db->exec('PRAGMA busy_timeout=3000');
        $this->db->exec('CREATE TABLE IF NOT EXISTS invoice (
            scope TEXT NOT NULL,
            provider TEXT NOT NULL,
            visit TEXT NOT NULL,
            operation TEXT NOT NULL,
            id TEXT NOT NULL UNIQUE,
            payload TEXT NOT NULL,
            PRIMARY KEY (scope, provider, visit),
            UNIQUE (scope, provider, operation)
        )');
    }

    public function register(string $scope, string $provider): array
    {
        $query = $this->db->prepare('SELECT payload FROM invoice WHERE scope=? AND provider=? ORDER BY visit');
        $query->execute([$scope, $provider]);
        return [
            'receipts' => array_map(static fn (string $payload): array => json_decode($payload, true, flags: JSON_THROW_ON_ERROR),
                $query->fetchAll(PDO::FETCH_COLUMN)),
            'issueRequests' => 0,
        ];
    }
}
