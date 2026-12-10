# Contribuir a VM Vault

> *English: issues and pull requests in English are welcome. The UI is in Spanish (Spain); new UI strings should be added in Spanish.*

Gracias por tu interés. VM Vault es un gestor de secretos, así que la seguridad pesa más que la velocidad de desarrollo.

## Antes de empezar

- **Vulnerabilidades**: no abras un issue público. Sigue [SECURITY.md](SECURITY.md#informar-de-vulnerabilidades).
- Para cambios grandes (nuevo hipervisor, cambios en el formato de la bóveda o en la criptografía), abre antes un issue para hablarlo.
- Lee [ARCHITECTURE.md](ARCHITECTURE.md) y [SECURITY.md](SECURITY.md).

## Entorno

Requisitos: .NET 10 SDK. Inno Setup 6 solo para generar el instalador de Windows.

```powershell
dotnet test                 # pruebas
.\tools\ui-run.ps1          # abre la interfaz en modo portable (.run\), sin tocar tus datos reales
```

En Linux: `tools/ui-run.sh --clean`.

## Reglas

- **Nunca** uses tu bóveda real ni credenciales reales en pruebas, capturas o issues. Usa el modo portable y datos inventados.
- Nada de secretos en logs, excepciones, argumentos de procesos ni archivos temporales.
- Procesos externos: siempre `IProcessRunner` (`ArgumentList`, sin shell). Nunca pases contraseñas por línea de comandos.
- SQL: solo consultas parametrizadas.
- Criptografía: solo bibliotecas reconocidas; nada de algoritmos propios.
- Cambios en el formato de la bóveda: sube `SchemaVersion`/`VaultHeader.CurrentVersion` y añade migración y prueba.
- Nuevos hipervisores: implementa `IHypervisorProvider` y regístralo en `App.ConfigureServices`. Las pruebas sin instalación real usan mocks y se indican como tales.
- Textos de interfaz en español de España. Las claves de recursos deben ser únicas entre diccionarios.
- La sincronización del inventario nunca debe borrar credenciales, notas ni registros del usuario.

## Pull requests

1. Crea una rama desde `main`.
2. Añade pruebas para lo que cambies. `dotnet test` debe pasar en local y en CI (Windows y Linux).
3. Actualiza `CHANGELOG.md` en «Sin publicar» y, si aplica, `SECURITY.md` / `ARCHITECTURE.md`.
4. Describe qué has probado y cómo (pruebas automáticas, simuladas o con un hipervisor real).

Al enviar una contribución aceptas que se publique bajo la [licencia MIT](LICENSE).
