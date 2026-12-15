<?php

declare(strict_types=1);

namespace BillingSim;

use Illuminate\Http\Request;
use OpenTelemetry\API\Trace\Propagation\TraceContextPropagator;
use OpenTelemetry\API\Trace\SpanKind;
use OpenTelemetry\Contrib\Otlp\OtlpHttpTransportFactory;
use OpenTelemetry\Contrib\Otlp\SpanExporter;
use OpenTelemetry\SDK\Common\Attribute\Attributes;
use OpenTelemetry\SDK\Resource\ResourceInfo;
use OpenTelemetry\SDK\Trace\SpanProcessor\SimpleSpanProcessor;
use OpenTelemetry\SDK\Trace\TracerProvider;

final class Trace
{
    public static function partner(Request $request, string $name, string $provider, ?string $operation, callable $action): mixed
    {
        $endpoint = getenv('OTEL_EXPORTER_OTLP_ENDPOINT');
        if (!$endpoint) {
            return $action(null);
        }
        $transport = (new OtlpHttpTransportFactory())->create(rtrim($endpoint,'/').'/v1/traces',
            'application/x-protobuf', timeout: 0.6, maxRetries: 0);
        $sdk = TracerProvider::builder()
            ->setResource(ResourceInfo::create(Attributes::create(['service.name'=>'rivergum-billing-simulator'])))
            ->addSpanProcessor(new SimpleSpanProcessor(new SpanExporter($transport)))
            ->build();
        $span = $sdk->getTracer('rivergum.billing')->spanBuilder($name)
            ->setParent(TraceContextPropagator::getInstance()->extract($request->headers->all()))
            ->setSpanKind(SpanKind::KIND_SERVER)
            ->setAttribute('billing.provider',$provider)
            ->setAttribute('billing.operation',$operation)
            ->startSpan();
        try {
            return $action($span);
        } finally {
            $span->end();
            $sdk->shutdown();
        }
    }
}
