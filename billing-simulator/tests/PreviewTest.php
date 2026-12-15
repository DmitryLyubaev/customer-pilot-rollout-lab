<?php

declare(strict_types=1);

use BillingSim\Preview;
use PHPUnit\Framework\TestCase;

final class PreviewTest extends TestCase
{
    public function testPositionalFixtureSwapsTwoAmountsWhileKeepingTotal(): void
    {
        $orders = [
            ['visit' => 'FIN-101', 'payer' => 'A'],
            ['visit' => 'FIN-102', 'payer' => 'B'],
        ];
        $lines = [
            ['visit' => 'FIN-102', 'cents' => 8000],
            ['visit' => 'FIN-101', 'cents' => 12000],
        ];
        $result = Preview::build($orders, $lines, 'positional');
        self::assertSame([8000, 12000], array_column($result, 'cents'));
        self::assertSame(['FIN-101', 'FIN-102'], array_column($result, 'visit'));
        self::assertSame(20000, array_sum(array_column($result, 'cents')));
    }
}
