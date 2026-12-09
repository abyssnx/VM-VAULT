# Arquitectura

```
src/
  VMVault.Core            Dominio (Machine, Credential, Category), contratos de hipervisor, sincronización de inventario
  VMVault.Security        Argon2id, AES-GCM, jerarquía de claves, generador y estimador de contraseñas
  VMVault.Infrastructure  Bóveda SQLite cifrada (VaultStore), importación CSV
  VMVault.Hypervisors     ProcessRunner seguro, VirtualBoxProvider, VmwareProvider
  VMVault.App             WPF + MVVM (CommunityToolkit.Mvvm), servicios de plataforma, vistas
tests/VMVault.Tests       xUnit: unitarias, con mocks y de integración (solo lectura) con VirtualBox real
tools/IconGen             Genera PNG e ICO desde el logotipo vectorial (Themes/Brand.xaml)
tools/ui-*.ps1            Pruebas de humo de la interfaz (UI Automation) en modo portable
installer/VMVault.iss     Instalador Inno Setup por usuario
build.ps1                 Tests → publish self-contained → ZIP portable → instalador → SHA256
```

Dependencias entre capas: `App → Infrastructure, Hypervisors, Security, Core`; `Infrastructure → Security, Core`; `Hypervisors → Core`. El dominio no depende de nada.

## Decisiones

| Decisión | Motivo |
|---|---|
| .NET 10 LTS, WPF, MVVM con CommunityToolkit.Mvvm | Requisitos del proyecto; soporte hasta 2028 |
| Tema Fluent de WPF (`ThemeMode`) | Controles modernos de Windows 11 en claro/oscuro sin plantillas propias; se marca como experimental en .NET 10 (aviso WPF0001 suprimido) |
| SQLite con registros JSON cifrados uno a uno, en lugar de cifrar columnas | Protege también los metadatos (nombres, IPs, usuarios); la búsqueda se hace en memoria tras desbloquear, suficiente para cientos o miles de máquinas |
| Formato propio en lugar de KDBX | KDBX no modela máquinas ni inventario; se reutilizan primitivas estándar (Argon2id, AES-GCM, HKDF, HMAC) sin criptografía propia. Ver SECURITY.md |
| Konscious Argon2 (gestionado) | Sin binarios nativos; validado con el vector de RFC 9106 en las pruebas |
| Apariencia generada en tiempo de ejecución (`Services/Appearance.cs`) | El color de acento sustituye los pinceles de acento del tema Fluent (que si no siguen el color de Windows); densidad y tamaño son recursos dinámicos. Las preferencias viven en `settings.json`, nunca en la bóveda |
| Proveedores de hipervisor tras `IHypervisorProvider` | Añadir Hyper-V, Proxmox u otros es implementar una clase y registrarla en `App.ConfigureServices` |
| Datos detectados (`Machine.Detected`) separados de los manuales | La actualización del inventario solo reescribe `Detected`, estado, id externo, ruta y fecha de visto |
| `NotifyIcon` de WinForms para la bandeja | Única API soportada para el área de notificación desde WPF sin dependencias extra |
| Publicación self-contained (no single-file) | Sin requerir el runtime de .NET; carpeta de programa estándar para el instalador |

## Sincronización de inventario

`InventorySync.Merge` empareja lo que informa el hipervisor con lo almacenado, en este orden:

1. Id externo **y** ruta iguales (todas las coincidencias exactas primero, para que un clon con el mismo UUID no robe la ficha del original).
2. Solo id externo (máquina movida de carpeta).
3. Solo ruta (máquina vuelta a registrar con otro UUID).
4. Si no hay coincidencia, se crea una ficha nueva.

Las fichas no informadas pasan a estado *No encontrada*; nunca se borran automáticamente.

## Flujo de arranque

`App.OnStartup` → mutex de instancia única (y tubería con nombre restringida al usuario para traer al frente la instancia abierta) → AppUserModelID → contenedor DI → tema → icono de bandeja → `UnlockWindow`. Al desbloquear se crea `MainWindow`, se ejecuta la copia automática si toca y se actualiza el inventario. Al bloquear se cierra la base de datos, se pone a cero la clave, se limpia el portapapeles propio y se oculta la ventana principal.
