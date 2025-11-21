Status Page API (High-Performance .NET 8 + Azure)
Overview

This project implements a high-performance backend API to monitor the health of multiple downstream services (Invoices, Contracts, Customer Info).
It demonstrates:
* Multi-layer caching (in-memory + Redis)
* Resilient API calls using Polly (retries, circuit breaker, timeout)
* Telemetry and observability with Application Insights and optional Azure Blob storage
* Structured service health responses for internal dashboards or support teams

It’s designed for scalable, maintainable, and observable production systems.

Features
Feature	            Description
Status Endpoint	    GET /api/status returns Running, Degraded, or Down for each downstream service
                    with latency and timestamp.
Multi-layer Cache	  Uses in-memory cache for fast access and Redis for distributed consistency.
                    Thread-safe via per-key locks.
Resiliency	        Polly policies: retries with exponential backoff, circuit breaker, and timeout 
                    per service.
Telemetry	          Tracks cache hits/misses, dependency calls, failures, and exceptions. 
                    Integrates with Application Insights + optional Azure Blob store.
Diagnostics	        /api/redis/{key} endpoint allows inspection of cache state for support teams.
Configuration	      TTLs, Redis connection, and telemetry storage configurable via appsettings.json.

Architecture Diagram
          +-----------------------+
          |   StatusPage.API      |
          |   (.NET 8)            |
          |   Controllers         |
          +-----------+-----------+
                      |
             GET /api/status
                      |
                      v
          +-----------+-----------+
          |       StatusService    |
          | Aggregates downstream  |
          | health + caching logic |
          +-----------+-----------+
                      |
        +-------------+-------------+
        |                           |
  +-----+-----+               +-----+-----+
  | Downstream |               |  Cache    |
  | Client     |               | Service   |
  | (HttpClient + Polly)       | (Memory + Redis) |
  +-----------+                +-----+-----+
        |                           |
        v                           v
+---------------+           +----------------+
| External APIs |           | Redis Cluster  |
| Invoices,     |           | (Distributed)  |
| Contracts,    |           +----------------+
| Customers     |
+---------------+

Notes:
* Polly ensures resilient calls: retry, timeout, circuit breaker.
* Cache prevents redundant downstream calls and reduces latency.
* Telemetry tracks performance, failures, and cache events.
* Designed for App Service scaling: multiple instances share Redis cache.

Configuration

appsettings.json example:
{
  "Cache": {
    "PerServiceTtlSeconds": 300,
    "AllStatusTtlSeconds": 300
  },
  "Redis": {
    "Connection": "127.0.0.1:6379"
  },
  "Telemetry": {
    "BlobConnectionString": "UseDevelopmentStorage=true",
    "BlobContainer": "statuspage-telemetry"
  }
}


Future Improvements
1. Dynamic service registration – configure monitored services via database or external file.
2. Advanced caching – sliding TTLs, cache warming, and finer-grained degradation states.
3. Historical metrics & dashboard – Azure Monitor / Prometheus integration, visualize trends.
4. Security & production readiness – authentication, rate limiting, Redis failover handling.
5. Bounded parallelism – for scaling to dozens of downstream APIs without overwhelming them.

Getting Started
1. Start MockServices on http://localhost:5005 for local downstream APIs.
2. Start StatusPage.Api on http://localhost:5086.
3. Call GET /api/status to get current health.
4. Optional: inspect cache via GET /api/redis/{key}.

Tech Stack
* .NET 8 Web API
* Polly – resiliency: retries, timeout, circuit breaker
* MemoryCache + Redis – multi-layer cache
* Application Insights – telemetry & logging
* Azure Blob Storage – optional telemetry persistence
* WireMock – mock downstream services for testing