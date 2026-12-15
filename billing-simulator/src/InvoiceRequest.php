<?php

declare(strict_types=1);

namespace BillingSim;

final class InvoiceRequest
{
    public static function key(): string
    {
        return getenv('BILLING_SIM_KEY') ?: 'local-fictional-billing-simulator';
    }

    public static function signed(string $scope, string $content, ?string $signature): bool
    {
        return is_string($signature) && hash_equals(hash_hmac('sha256', $scope."\n".$content, self::key()), $signature);
    }

    public static function parse(string $provider, array $input): ?array
    {
        $line = $input['line'] ?? null;
        if (!is_array($line) || ($line['provider'] ?? null) !== $provider ||
            !self::id($line['visit'] ?? null) || !self::id($line['payer'] ?? null) ||
            ($line['payer'] ?? '') === 'Warranty' || ($line['currency'] ?? '') !== 'AUD' ||
            !is_int($line['cents'] ?? null) || $line['cents'] <= 0 ||
            !self::id($input['mapping'] ?? null) || !is_int($input['revision'] ?? null) || $input['revision'] <= 0 ||
            !is_string($input['operation'] ?? null) || !preg_match('/\A[a-f0-9-]{36}\z/', $input['operation'])) {
            return null;
        }

        return ['operation'=>$input['operation'], 'line'=>[
            'provider'=>$provider, 'visit'=>$line['visit'], 'payer'=>$line['payer'],
            'currency'=>$line['currency'], 'cents'=>$line['cents']],
            'revision'=>$input['revision'], 'mapping'=>$input['mapping']];
    }

    private static function id(mixed $value): bool
    {
        return is_string($value) && preg_match('/\A[A-Za-z0-9_-]{1,48}\z/', $value) === 1;
    }
}
