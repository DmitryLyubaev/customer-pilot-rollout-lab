<?php

declare(strict_types=1);

use BillingSim\Store;
use PHPUnit\Framework\TestCase;

final class IssueContractTest extends TestCase
{
    public function testImmutableObligationIsScopedByRunAndProvider(): void
    {
        $store = new Store(':memory:');
        $payload = ['operation'=>'21d41d00-bdbd-4d87-95d9-5d4a1194cd22',
            'line'=>['provider'=>'rivergum','visit'=>'FIN-101','payer'=>'A','currency'=>'AUD','cents'=>12000],
            'revision'=>1,'mapping'=>'rivergum-1'];
        $one = $store->issue('pilot', $payload);
        self::assertSame($one, $store->issue('pilot', $payload));
        $altered = $payload;
        $altered['line']['payer'] = 'B';
        self::assertNull($store->issue('pilot', $altered));
        $altered = $payload;
        $altered['operation'] = '21d41d00-bdbd-4d87-95d9-5d4a1194cd23';
        self::assertNull($store->issue('pilot', $altered));
        self::assertSame($one, $store->lookup('pilot', 'rivergum', $payload['operation']));
        self::assertNull($store->lookup('pilot', 'wattle', $payload['operation']));
        self::assertNull($store->lookup('another_run', 'rivergum', $payload['operation']));
        $altered = $payload;
        $altered['line']['provider'] = 'wattle';
        self::assertNotSame($one['invoiceId'], $store->issue('pilot', $altered)['invoiceId']);
        self::assertSame(4, $store->register('pilot', 'rivergum')['issueRequests']);
        self::assertCount(1, $store->register('pilot', 'rivergum')['receipts']);
        self::assertCount(1, $store->register('pilot', 'wattle')['receipts']);
    }
}
