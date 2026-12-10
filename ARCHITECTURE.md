# Arquitectura

```
src/
  VMVault.Core            Dominio (Machine, Credential, Category), contratos de hipervisor, sincronización de inventario
  VMVault.Security        Argon2id, AES-GCM, jerarquía de claves, generador y estimador de contraseñas
  VMVault.Infrastructure  Bóveda SQLite cifrada (VaultStore), importación CSV
  VMVault.Hypervisors     ProcessRunner seguro, VirtualBoxProvider, VmwareProvider
  VMVault.Presentation    View models (CommunityToolkit.Mvvm) y servicios de aplicación, sin dependencias de interfaz;
                          contratos de plataforma en Platform/Abstractions.cs
  VMVault.App             Avalonia UI: vistas, temas, implementación de los contratos (Platform/Windows, Platform/Unix)
tests/VMVault.Tests       xUnit: unitarias, con mocks y de integración (solo lectura) con VirtualBox real
tools/IconGen             Genera PNG e ICO desde el logotipo vectorial (Themes/Brand.axaml), Avalonia sin ventana
tools/ui-*.ps1, ui-run.sh Pruebas de humo de la interfaz en modo portable (Windows: UI Automation)
installer/VMVault.iss     Instalador Inno Setup por usuario
build.ps1                 Tests → publish self-contained → ZIP portable → instalador → SHA256
```

Dependencias entre capas: `App → Presentation → Infrastructure, Hypervisors, Security, Core`; `Infrastructure → Security, Core`; `Hypervisors → Core`. El dominio no depende de nada.

## Decisiones

| Decisión | Motivo |
|---|---|
| .NET 10 LTS, MVVM con CommunityToolkit.Mvvm | Requisitos del proyecto; soporte hasta 2028 |
| **Avalonia UI 12 en lugar de WPF** (0.7.0) | WPF solo existe en Windows. Avalonia (MIT) usa XAML y MVVM como WPF, así que los view models se reutilizan sin cambios de fondo, y funciona en Windows, Linux y macOS. Alternativas descartadas: MAUI (sin Linux), Uno (más dependencias para escritorio), Electron/Tauri (reescribir en otro lenguaje). El paquete de telemetría de compilación de Avalonia (`Avalonia.BuildServices`) se excluye en los `.csproj` |
| Contratos de plataforma (`IClipboardBackend`, `IIdleMonitor`, `ISessionLockMonitor`, `IAutoStart`, `IConnectionLauncher`, `IDialogService`, `IAppearanceHost`, `IUiScheduler`) | Los view models no conocen la interfaz ni el sistema; cada sistema registra sus implementaciones en `App.ConfigureServices` (`AddWindowsPlatform` / `AddUnixPlatform`) y las pruebas usan dobles en memoria |
| Tema Fluent de Avalonia con diccionarios por variante (`ThemeDictionaries`) | Claro/oscuro con `RequestedThemeVariant`; el acento sustituye `SystemAccentColor` y sus tonos |
| SQLite con registros JSON cifrados uno a uno, en lugar de cifrar columnas | Protege también los metadatos (nombres, IPs, usuarios); la búsqueda se hace en memoria tras desbloquear, suficiente para cientos o miles de máquinas |
| Formato propio en lugar de KDBX | KDBX no modela máquinas ni inventario; se reutilizan primitivas estándar (Argon2id, AES-GCM, HKDF, HMAC) sin criptografía propia. Ver SECURITY.md |
| Konscious Argon2 (gestionado) | Sin binarios nativos; validado con el vector de RFC 9106 en las pruebas |
| Apariencia aplicada en tiempo de ejecución (`Platform/AvaloniaPlatform.cs`, `AppearanceHost`) | El color de acento sustituye los recursos de acento del tema Fluent; densidad y tamaño son recursos dinámicos. Las preferencias viven en `settings.json`, nunca en la bóveda |
| Proveedores de hipervisor tras `IHypervisorProvider` | Añadir Hyper-V, Proxmox u otros es implementar una clase y registrarla en `App.ConfigureServices` |
| Datos detectados (`Machine.Detected`) separados de los manuales | La actualización del inventario solo reescribe `Detected`, estado, id externo, ruta y fecha de visto |
| `TrayIcon` de Avalonia para la bandeja | Multiplataforma (Windows, StatusNotifier en Linux, barra de menús en macOS); si el escritorio no tiene área de notificación, la ventana nunca se oculta en ella |
| Publicación self-contained (no single-file) | Sin requerir el runtime de .NET; carpeta de programa estándar para el instalador |

## Sincronización de inventario

`InventorySync.Merge` empareja lo que informa el hipervisor con lo almacenado, en este orden:

1. Id externo **y** ruta iguales (todas las coincidencias exactas primero, para que un clon con el mismo UUID no robe la ficha del original).
2. Solo id externo (máquina movida de carpeta).
3. Solo ruta (máquina vuelta a registrar con otro UUID).
4. Si no hay coincidencia, se crea una ficha nueva.

Las fichas no informadas pasan a estado *No encontrada*; nunca se borran automáticamente.

## Servidores remotos

Los hosts que se administran por navegador (Proxmox VE, ESXi, vCenter…) son registros `Machine` con `Hypervisor = Server` y `ServerType`. Así reutilizan la ficha, las credenciales, las notas, las categorías, los favoritos y la búsqueda sin duplicar modelo. No tienen proveedor en `InventoryService`, por lo que el inventario nunca los toca (`Machine.IsInventoried` es falso, igual que en las máquinas manuales).

`ServerEndpoints.BuildUrl` (Core) convierte lo que escribe el usuario en la URL de la interfaz web con el puerto y la ruta de cada producto; `ServerWeb` (Presentation) crea el registro, calcula la URL de respaldo a partir de la IP y rellena las credenciales nuevas como acceso web. La apertura pasa por `IConnectionLauncher.Web`, que vuelve a validar `http`/`https`.

Introducen el **esquema v2** de la bóveda: los valores nuevos del enumerado no los entiende una versión anterior, así que `VaultService` llama a `VaultStore.UpgradeSchema()` al desbloquear la bóveda de trabajo (solo cambia el marcador; los registros v1 son válidos en v2). `VaultStore.Open` no migra, para que verificar una copia no la modifique.

### Proxmox VE por API

`ProxmoxClient` (Hypervisors) es un cliente HTTP de solo lectura (`/api2/json/version` y `/cluster/resources?type=vm`) autenticado con un token de API. `ProxmoxService` (Presentation) descifra el secreto del token (credencial `ApiToken` del servidor) solo para construir la cabecera, y fusiona el resultado con `InventorySync.Merge` usando como conjunto únicamente las fichas de ese servidor (`ParentServerId`), de modo que dos servidores con el mismo `vmid` no se pisan y nunca se borran fichas. Las máquinas leídas usan `Hypervisor = Proxmox`, `ExternalId = "qemu/100"` y `Node`. No es un `IHypervisorProvider`: depende de un registro de servidor y de un secreto, no de una herramienta local, y no admite acciones.

## Flujo de arranque

`Program.Main` → instancia única (mutex en Windows; archivo de bloqueo por usuario en `$XDG_RUNTIME_DIR` en Linux/macOS) y tubería con nombre restringida al usuario para traer al frente la instancia abierta → AppUserModelID (Windows) → Avalonia → `App.OnFrameworkInitializationCompleted`: contenedor DI → tema → icono de bandeja → `UnlockWindow`. Al desbloquear se crea `MainWindow`, se ejecuta la copia automática si toca y se actualiza el inventario. Al bloquear se cierra la base de datos, se pone a cero la clave, se limpia el portapapeles propio y se oculta la ventana principal.
