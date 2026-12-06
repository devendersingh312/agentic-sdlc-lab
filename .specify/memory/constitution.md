# DocFlow Constitution

DocFlow enables users to securely store, organize, access, and share documents.

## Core Principles

### I. Security and Data Isolation

- Protected operations MUST enforce authentication and authorization on the server.
- Document and workspace access MUST be limited to authorized users.
- Permissions MUST grant only the access required for the intended operation.
- Credentials and sensitive document content MUST be kept out of source control, logs, and
  error responses.

### II. Simplicity and Maintainability

- Prefer the simplest design that satisfies current requirements.
- Maintain clear responsibilities and boundaries between application modules.
- Additional services, infrastructure, and abstractions MUST have a documented justification.
- Avoid speculative features, premature optimization, and unnecessary dependencies.
- Code MUST be written so people can understand, maintain, and evolve it over time.
- Prefer clear, idiomatic implementations. Avoid unnecessary indirection, duplicated logic,
  boilerplate, and comments that merely restate the code.

### III. Specification-Driven Development

- New features and significant behavioral changes MUST have defined requirements and verifiable
  acceptance criteria before implementation begins.
- Implementation MUST remain consistent with the agreed requirements.
- Documentation effort MUST be proportional to the change's complexity and impact.

### IV. Correctness and Testability

- Changes affecting application behavior MUST include or update appropriate automated tests
  covering affected business behavior, integration boundaries, and relevant failure scenarios.
- Security-sensitive functionality MUST include tests for unauthorized access and permission
  boundaries.
- Existing tests MUST pass before changes are merged.
- Tests MUST validate meaningful behavior. Arbitrary coverage percentages MUST NOT drive test
  design.

### V. Reliability and Operability

- Application failures MUST be handled explicitly without exposing sensitive information.
- Structured logs MUST provide enough context to diagnose significant application failures.
- Operations that modify persistent data MUST preserve data integrity.
- Additional observability and resilience mechanisms require an operational justification.

## Technical Constraints

- The backend MUST use C# and ASP.NET Core on .NET 10.
- The frontend MUST use React and TypeScript.
- Metadata MUST be persisted in SQL Server.
- Documents MUST be stored in Azure Blob Storage. Local development MUST use Azurite.
- DocFlow MUST start as a modular monolith.
- Architectural and infrastructure changes MUST be justified by actual requirements.

## Development Workflow and Quality Gates

- Application source code and relevant engineering artifacts MUST be kept under version control.
- Changes MUST satisfy their acceptance criteria and pass applicable automated quality checks.
- Changes MUST be reviewed before merging.
- Significant architectural decisions MUST have a documented rationale.
- Development and deployment processes SHOULD be reproducible so engineers can repeat them
  consistently.

## Governance

- This constitution defines the engineering rules that apply across DocFlow features.
- Feature plans and code reviews MUST evaluate compliance with this constitution.
- Exceptions MUST be documented with their scope and justification and approved before use.
- Amendments MUST be reviewed and approved before adoption. Each amendment MUST update the
  version and last-amended date.
- Version changes MUST follow semantic versioning. Use a major increment for backward-incompatible
  governance changes, a minor increment for new principles or material additions that preserve
  existing obligations, and a patch increment for clarifications that leave obligations unchanged.

**Version**: 1.1.0 | **Ratified**: 2026-12-06 | **Last Amended**: 2026-12-06
