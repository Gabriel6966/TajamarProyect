# Integración continua

**Carpeta:** `.github/workflows/` · **Responsable propuesto:** P4

> Documento de propuesta. Lo marcado con ❓ lo tiene que decidir el equipo.

## Para qué sirve

Compila y prueba cada PR.

## Requisitos

- Se ejecuta en PR hacia `dev`.
- No contiene contraseñas reales.

## Qué va en cada archivo

### `ci.yml.ejemplo → ci.yml`

- Disparador `pull_request` sobre `dev`.
- `actions/checkout` y `actions/setup-dotnet` con .NET 10.
- SQL Server como servicio (en Linux no hay LocalDB).
- Variable `TAJAMAR_TEST_SQLSERVER`.
- `dotnet restore`, `dotnet build --no-restore`, `dotnet test --no-build`.

## Qué hace falta para que funcione

- Código del PR #2 en `dev`.

## Hecho cuando

- [ ] Un PR muestra el resultado de compilar y probar.

## Ramas sugeridas

Todas parten de `dev` y vuelven con un PR revisado por otra persona.

- `chore/ci`

## Commits sugeridos

| Tarea | Mensaje |
|---|---|
| CI | `Compila y prueba cada PR hacia dev` |
