# ADR 0005. Supported .NET LTS platform

**Status:** Proposed for Phase 04.

**Context.** The app and xUnit project target `net8.0`; EF Core and `dotnet-ef` are pinned to 8.0.8. Microsoft release metadata lists .NET 8 end of support as 2026-11-10 and .NET 10 LTS as active with end of support on 2028-11-14. [Microsoft release metadata](https://builds.dotnet.microsoft.com/dotnet/release-metadata/releases-index.json)

**Decision.** Move to the supported .NET 10 LTS SDK and compatible package lines on a dedicated upgrade branch. Align both projects, NuGet dependencies, EF CLI tools and SDK pin, and confirm Visual Studio and CI support. Validate schema parity and behavior on SQL Server and Windows before integration. Retain Razor Pages and Identity.

**Alternatives and consequences.** Continuing on .NET 8 delays migration but leaves an unsupported runtime. Combining the upgrade with tenancy broadens regression scope. Separate delivery makes SQL translation, authentication, packaging and runtime changes attributable. Patch routinely after migration and validate restored dependency advisories. Phase 03 leaves runtime and dependencies unchanged.
