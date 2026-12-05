# ADR-FE-002: API Contract Ownership and Type Generation

**Status:** Proposed  
**Decision:** Minimal API/OpenAPI is the contract source; generate a CI OpenAPI artifact and `openapi-typescript` declarations; own HTTP behavior in a small local wrapper.  
**Context/evidence:** `AddOpenApi`, Development-only `MapOpenApi`, no current artifact/client, `GAP-013`.  
**Alternatives:** hand-maintained TS DTOs (drift); generated operation/runtime client (more generated runtime policy).  
**Consequences:** requires reproducible build-time generation, contract diff policy, and owner API-versioning decision. Types are not runtime validation.

