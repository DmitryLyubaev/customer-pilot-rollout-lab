<?php

declare(strict_types=1);

namespace BillingSim;

final class Preview
{
    public static function valid(array $input): bool
    {
        if (!in_array($input['mode'] ?? '', ['positional', 'identity'], true) || !is_array($input['orders'] ?? null)
            || !is_array($input['lines'] ?? null) || count($input['orders']) !== count($input['lines'])
            || count($input['orders']) > 1000 || !array_is_list($input['orders']) || !array_is_list($input['lines'])) {
            return false;
        }
        foreach ($input['orders'] as $order) {
            if (!is_array($order) || !is_string($order['provider'] ?? null) || !is_string($order['visit'] ?? null)
                || !is_string($order['payer'] ?? null) || ($order['currency'] ?? null) !== 'AUD') {
                return false;
            }
        }
        foreach ($input['lines'] as $line) {
            if (!is_array($line) || !is_string($line['visit'] ?? null) || !is_int($line['cents'] ?? null) || $line['cents'] < 0) {
                return false;
            }
        }
        return true;
    }

    public static function build(array $orders, array $lines, string $mode): array
    {
        if ($mode === 'identity') {
            $byVisit = array_column($lines, 'cents', 'visit');
            if (count($byVisit) !== count($lines) ||
                array_diff(array_column($orders, 'visit'), array_keys($byVisit)) !== []) {
                throw new \InvalidArgumentException('Missing, duplicate or unexpected service line');
            }
            return array_map(static fn (array $order): array => [
                ...$order, 'cents' => $byVisit[$order['visit']],
            ], $orders);
        }

        return array_map(static function (array $order, int $index) use ($lines): array {
            $order['cents'] = $lines[$index]['cents'];
            return $order;
        }, $orders, array_keys($orders));
    }
}
