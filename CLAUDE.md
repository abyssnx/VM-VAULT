# CLAUDE.md — VM Vault

Guía para sesiones de Claude en este repositorio. Las instrucciones completas del proyecto viven en la configuración del proyecto; aquí solo lo operativo.

## Antes de empezar
1. Lee `PROJECT_STATUS.md` y `ROADMAP.md`. No repitas tareas hechas.
2. `git status` y `dotnet test` deben estar limpios antes de cambiar nada.

## Comandos
- Pruebas: `dotnet test`
- Build completo (instalador + portable): `.\build.ps1`
- Probar la interfaz sin tocar los datos reales: `.\tools\ui-run.ps1` (Windows) o `tools/ui-run.sh` (Linux), modo portable en `.run/`; `. .\tools\ui-smoke.ps1` para UI Automation en Windows.
- Regenerar iconos tras cambiar el logo en `Themes/Brand.axaml`: `dotnet run --project tools/IconGen -- .`
- Exporta `AVALONIA_TELEMETRY_OPTOUT=1` al compilar.

## Reglas
- Nunca usar la bóveda real (`%LOCALAPPDATA%\VMVault`) en pruebas ni credenciales reales.
- No ejecutar acciones que cambien el estado de VMs del usuario (start/stop/suspend) sin su permiso.
- Nada de secretos en logs, excepciones, argumentos de procesos o archivos temporales.
- Procesos externos: siempre `IProcessRunner` (ArgumentList, sin shell).
- SQL: solo parámetros.
- Nuevos hipervisores: implementar `IHypervisorProvider` y registrarlo en `App.ConfigureServices`.
- Cambios en el formato de la bóveda: subir `SchemaVersion`/`VaultHeader.CurrentVersion` y añadir migración y prueba.
- Textos de interfaz en español de España.
- Al terminar: actualizar `CHANGELOG.md`, `PROJECT_STATUS.md` y, si aplica, `SECURITY.md` / `ARCHITECTURE.md`.
- Las claves de recursos XAML deben ser únicas entre diccionarios (un conflicto `Label` rompió el arranque en 0.1.0).
- Interfaz en Avalonia (`src/VMVault.App`); view models y servicios en `src/VMVault.Presentation`, que no puede referenciar Avalonia. Lo que dependa del sistema va detrás de un contrato de `Presentation/Platform/Abstractions.cs`, con implementación en `App/Platform/Windows` o `App/Platform/Unix`.
- No añadir paquetes que envíen telemetría (mantener excluido `Avalonia.BuildServices`).
