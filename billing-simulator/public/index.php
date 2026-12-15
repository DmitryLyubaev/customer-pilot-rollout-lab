<?php

declare(strict_types=1);

use Illuminate\Foundation\Application;
use Illuminate\Http\Request;
use Illuminate\Support\Facades\Route;
use BillingSim\Preview;
use BillingSim\InvoiceRequest;
use BillingSim\Store;
use BillingSim\Trace;

require dirname(__DIR__).'/vendor/autoload.php';

$app = Application::configure(basePath: dirname(__DIR__))
    ->withRouting(using: static function (): void {
        Route::get('/health', static fn () => response()->json(['ready' => true]));
        Route::prefix('runs/{scope}')->where(['scope' => '[a-z][a-z0-9_]{0,62}'])->group(static function (): void {
            Route::post('/preview', static function (Request $request) {
                $input = $request->json()->all();
                if (!Preview::valid($input)) {
                    return response()->json(['error' => 'Invalid preview request'], 422);
                }
                try {
                    return response()->json(Preview::build($input['orders'], $input['lines'], $input['mode']));
                } catch (InvalidArgumentException $error) {
                    return response()->json(['error' => $error->getMessage()], 422);
                }
            });
            Route::post('/providers/{provider}/issue', static function (Request $request, string $scope, string $provider) {
                if (!InvoiceRequest::signed($scope, $request->getContent(), $request->header('X-Billing-Signature'))) {
                    return response()->json(['error'=>'Portal signature required'], 403);
                }
                $order = InvoiceRequest::parse($provider, $request->json()->all());
                if ($order === null) {
                    return response()->json(['error'=>'Invalid invoice order'], 422);
                }
                $receipt = Trace::partner($request,'billing.partner.issue',$provider,$order['operation'],
                    static function ($span) use ($scope, $order) {
                        $receipt = (new Store())->issue($scope, $order);
                        $span?->setAttribute('billing.outcome',$receipt === null ? 'Conflict' : 'Committed');
                        return $receipt;
                    });
                if ($receipt === null) {
                    return response()->json(['error'=>'Existing invoice has different evidence'], 409);
                }
                if ($request->header('X-Billing-Drill') === 'LoseReply') {
                    // Commit succeeded. Deliberately close with an incomplete response body.
                    return response('', 200, ['Content-Type'=>'application/json', 'Content-Length'=>'64', 'Connection'=>'close']);
                }
                return response()->json($receipt);
            });
            Route::get('/providers/{provider}/receipts/{operation}', static function (Request $request, string $scope, string $provider, string $operation) {
                $drill = $request->query('drill');
                if ($drill === 'Unavailable') {
                    return response()->json(['error'=>'Receipt service unavailable'],503);
                }
                $receipt = Trace::partner($request,'billing.partner.lookup',$provider,$operation,
                    static function ($span) use ($scope, $provider, $operation) {
                        $receipt = (new Store())->lookup($scope,$provider,$operation);
                        $span?->setAttribute('billing.outcome',$receipt === null ? 'Unknown' : 'Found');
                        return $receipt;
                    });
                if ($receipt === null) {
                    return response()->json(['error'=>'Receipt not observed'],404);
                }
                if ($drill === 'Mismatch') {
                    $receipt['line']['payer'] = 'Unverified';
                }
                return response()->json($receipt);
            });
            Route::get('/providers/{provider}/register', static function (string $scope, string $provider) {
                return response()->json((new Store())->register($scope, $provider));
            });
        });
    })
    ->create();

$app->handleRequest(Request::capture());
