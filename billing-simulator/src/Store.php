<?php

declare(strict_types=1);

namespace BillingSim;

use PDO;
use Throwable;

final class Store
{
    private PDO $db;

    public function __construct(?string $file = null)
    {
        $this->db = new PDO('sqlite:'.($file ?? (getenv('BILLING_DB') ?: '/data/billing.sqlite')));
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
        $this->db->exec('CREATE TABLE IF NOT EXISTS issue_request (
            scope TEXT NOT NULL, provider TEXT NOT NULL, operation TEXT NOT NULL
        )');
    }

    public function issue(string $scope, array $order): ?array
    {
        $provider = $order['line']['provider'];
        $visit = $order['line']['visit'];
        $operation = $order['operation'];
        $this->db->exec('BEGIN IMMEDIATE');
        try {
            $record = $this->db->prepare('INSERT INTO issue_request(scope,provider,operation) VALUES(?,?,?)');
            $record->execute([$scope, $provider, $operation]);
            $existing = $this->db->prepare('SELECT payload FROM invoice WHERE scope=? AND provider=? AND (visit=? OR operation=?)');
            $existing->execute([$scope, $provider, $visit, $operation]);
            $payloads = $existing->fetchAll(PDO::FETCH_COLUMN);
            if (count($payloads) > 0) {
                $this->db->exec('COMMIT');
                if (count($payloads) !== 1) {
                    return null;
                }
                $receipt = self::decode($payloads[0]);
                $previous = $receipt;
                unset($previous['invoiceId']);
                return $previous === $order ? $receipt : null;
            }

            $receipt = [...$order, 'invoiceId' => 'INV-'.bin2hex(random_bytes(8))];
            $insert = $this->db->prepare('INSERT INTO invoice(scope,provider,visit,operation,id,payload) VALUES(?,?,?,?,?,?)');
            $insert->execute([$scope, $provider, $visit, $operation, $receipt['invoiceId'],
                json_encode($receipt, JSON_THROW_ON_ERROR)]);
            $this->db->exec('COMMIT');
            return $receipt;
        } catch (Throwable $error) {
            $this->db->exec('ROLLBACK');
            throw $error;
        }
    }

    public function lookup(string $scope, string $provider, string $operation): ?array
    {
        $query = $this->db->prepare('SELECT payload FROM invoice WHERE scope=? AND provider=? AND operation=?');
        $query->execute([$scope, $provider, $operation]);
        $value = $query->fetchColumn();
        return $value === false ? null : self::decode($value);
    }

    public function register(string $scope, string $provider): array
    {
        $this->db->beginTransaction();
        try {
            $query = $this->db->prepare('SELECT payload FROM invoice WHERE scope=? AND provider=? ORDER BY visit');
            $query->execute([$scope, $provider]);
            $receipts = array_map(self::decode(...), $query->fetchAll(PDO::FETCH_COLUMN));
            $count = $this->db->prepare('SELECT count(*) FROM issue_request WHERE scope=? AND provider=?');
            $count->execute([$scope, $provider]);
            $requests = (int) $count->fetchColumn();
            $this->db->commit();
            return ['receipts' => $receipts, 'issueRequests' => $requests];
        } catch (Throwable $error) {
            $this->db->rollBack();
            throw $error;
        }
    }

    private static function decode(string $value): array
    {
        return json_decode($value, true, flags: JSON_THROW_ON_ERROR);
    }
}
