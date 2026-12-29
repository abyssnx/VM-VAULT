# Roadmap

## Hecho
- **0.8.1**: el creador pasa a ser Abyss y se avisa de que la aplicación no está firmada (instalador, *Acerca de* y documentación).
- **0.8.0**: barra lateral personalizable (mostrar, ocultar y reordenar apartados) y ventanas ajustadas al área de trabajo de la pantalla.
- **0.7.0**: fase 1 multiplataforma: interfaz en Avalonia, lógica separada en `VMVault.Presentation`, arranque en Linux, apartado «Servidores», inventario de Proxmox VE por API y paquetes para Linux y macOS (experimental).
- **0.6.0**: informe de salud, snapshots (crear/restaurar) y plantillas de laboratorio.
- **0.5.0**: módulos WSL y Docker; apartados de hipervisores no instalados ocultos.
- **0.4.0**: hipervisores como módulos activables y módulo Hyper-V.
- **0.3.0**: interfaz personalizable y asistente de primer inicio.
- **0.2.1**: color de marca propio, etiquetas de estado e hipervisor, textos guía y estados vacíos.
- **0.2.0**: cierre de ventanas secundarias al bloquear, espera progresiva tras fallos de desbloqueo, actualización sobre 0.1.0 verificada, aviso de valores fuera de rango en Configuración, CI en GitHub Actions y búsqueda rápida Ctrl+K.
- **0.1.0**: fases 1 a 7 y 10 del plan: arquitectura, bóveda cifrada, interfaz y credenciales, VirtualBox, VMware, organización y conexiones, copias e integración con Windows, instalador.

## Multiplataforma
- **Fase 2 · Linux**: módulo KVM/libvirt (`virsh`), rutas de VBoxManage/vmrun en Linux, desbloqueo opcional con libsecret, bloqueo al bloquear la sesión e inactividad del sistema (D-Bus/logind), autoarranque XDG, SSH en el terminal y RDP con xfreerdp/Remmina, paquete .deb. ~~AppImage y tar.gz~~, ~~CI de Linux~~ (0.7.0).
- **Fase 3 · macOS**: pruebas en un equipo real. ~~Paquete experimental en cada release~~ (0.7.0).

## Siguiente (sin versión asignada)

### P1 · Rapidez de acceso a credenciales (objetivo principal de uso diario)
7. **Atajos en el listado.** Ctrl+Shift+U y Ctrl+Shift+P copian el usuario y la contraseña de la credencial principal de la máquina seleccionada.
8. **Menú de la bandeja** con favoritos: copiar credenciales sin abrir la ventana.
9. **Búsqueda global en vivo** con resultados de máquinas y credenciales mientras se escribe.

### P1 · Funcionalidad
10. **Vista previa de Markdown** en Notas (editor y vista divididos, con resaltado de bloques de código).
11. ~~**Snapshots**~~ (0.6.0, sin eliminar): crear y restaurar con confirmación explícita (VBoxManage snapshot / vmrun snapshot).
12. **Duplicar ficha** para clones de laboratorio (copia las credenciales a la nueva máquina).

### P2
14. Desbloqueo con Windows Hello / DPAPI como opción, manteniendo la contraseña maestra.
15. Exportación de la documentación de una máquina a Markdown, sin contraseñas.
16. ~~Proveedor Hyper-V~~ (0.4.0).
17. ~~WSL y Docker~~ (0.5.0).
18. ~~Apartado «Servidores» con acceso web~~ (0.7.0: Proxmox VE/Backup, ESXi, vCenter, XCP-ng, cortafuegos, NAS). ~~Inventario de solo lectura de Proxmox VE por API~~ (0.7.0). **Siguiente:** IPs de las VMs de Proxmox vía QEMU guest agent, acciones iniciar/apagar con un token con VM.PowerMgmt (con confirmación), y lectura de ESXi/vSphere, QEMU/KVM (libvirt por SSH), EVE-NG. GNS3 local (API en `localhost:3080`) cuando haya una instalación para probar.

## Verificación pendiente
| Qué | Cómo |
|---|---|
| Iniciar, apagar, suspender y abrir en VirtualBox | Con una VM desechable creada para la prueba, nunca con las tuyas sin permiso |
| Hyper-V con VMs reales (inventario, acciones, IP) | Requiere añadir tu usuario a «Administradores de Hyper-V» |
| VMware con una VM real (IP vía VMware Tools, snapshots, `.vmx` en carpeta propia) | VM de prueba o una tuya, con tu permiso |
| Bloqueo al bloquear Windows (Win+L) y por inactividad | Prueba manual guiada |
| Restaurar una copia y cambiar la contraseña maestra desde la interfaz | Script de UI Automation en modo portable |
| Tema claro completo, escalado al 125/150/200 % y varios monitores | Capturas en cada configuración |
| Windows 10 22H2 | VM de prueba |
| **Interfaz Avalonia en Windows (0.7.0)**: portapapeles Win32, Win+L, bandeja, autoarranque, UI Automation, instalador | Prueba manual guiada + `tools/ui-smoke.ps1` |
| Ventana de bandeja, minimizar, instancia única y arranque con Windows | Prueba manual guiada |
| Rendimiento con 500 máquinas y 2.000 credenciales | Bóveda generada por prueba |

## Mantenimiento
- Actualizar los paquetes de prueba (xunit 2.5.3 → 2.9.x, coverlet 6.0 → 10.x). `dotnet list package --vulnerable`: sin vulnerabilidades a 2026-12-09.
- Revisión de licencias de las dependencias (MIT: CommunityToolkit.Mvvm, Konscious Argon2, Microsoft.Data.Sqlite, DI).

## Más adelante
- Localización a otros idiomas, firma de código, auditoría de seguridad externa.
