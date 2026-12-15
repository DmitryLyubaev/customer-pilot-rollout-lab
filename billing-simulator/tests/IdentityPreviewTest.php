<?php

declare(strict_types=1);

use BillingSim\Preview;
use PHPUnit\Framework\TestCase;

final class IdentityPreviewTest extends TestCase
{
    public function testJoinPreservesAmountsWhenLinesArePermuted(): void
    {
        $orders = [
            ['visit' => 'FIN-101', 'payer' => 'A'],
            ['visit' => 'FIN-102', 'payer' => 'B'],
        ];
        $lines = [
            ['visit' => 'FIN-102', 'cents' => 8000],
            ['visit' => 'FIN-101', 'cents' => 12000],
        ];
        $actual = Preview::build($orders, $lines, 'identity');
        self::assertSame([12000,8000], array_column($actual, 'cents'));
        self::assertSame($actual, Preview::build($orders, array_reverse($lines), 'identity'));
    }
}
