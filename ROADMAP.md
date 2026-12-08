# Roadmap

## Hecho (0.1.0)
Fases 1 a 7 y 10 del plan: arquitectura, bóveda cifrada, interfaz y credenciales, VirtualBox, VMware, organización y conexiones, copias e integración con Windows, instalador.

## 0.2.0 — plan priorizado

### P0 · Seguridad y robustez (bloquean la versión)
1. **Cerrar diálogos al bloquear.** Si la bóveda se bloquea con el editor de credenciales abierto, las notas privadas descifradas podrían seguir en pantalla o reaparecer al desbloquear. Todas las ventanas secundarias se cerrarán al bloquear, con una prueba de UI.
2. **Freno a intentos de desbloqueo.** Añadir espera progresiva tras fallos consecutivos de contraseña maestra (además del coste de Argon2id).
3. **Actualización sobre 0.1.0.** Instalar 0.2 encima de 0.1 y verificar que la bóveda, los ajustes y las copias se conservan. Añadir una prueba de migración de esquema.
4. **Validación de campos numéricos en Configuración.** Los valores no válidos hoy se ignoran sin aviso; se mostrará un error en el propio campo.
5. **CI en GitHub Actions** (windows-latest) con `dotnet test`, `dotnet list package --vulnerable` y la compilación del instalador en cada push.

### P1 · Rapidez de acceso a credenciales (objetivo principal de uso diario)
6. **Paleta rápida (Ctrl+K).** Buscar una máquina o credencial y copiar el usuario o la contraseña con el teclado, sin navegar por la interfaz.
7. **Atajos en el listado.** Ctrl+Shift+U y Ctrl+Shift+P copian el usuario y la contraseña de la credencial principal de la máquina seleccionada.
8. **Menú de la bandeja** con favoritos: copiar credenciales sin abrir la ventana.
9. **Búsqueda global en vivo** con resultados de máquinas y credenciales mientras se escribe.

### P1 · Funcionalidad
10. **Vista previa de Markdown** en Notas (editor y vista divididos, con resaltado de bloques de código).
11. **Snapshots**: crear y restaurar con confirmación explícita (VBoxManage snapshot / vmrun snapshot).
12. **Duplicar ficha** para clones de laboratorio (copia las credenciales a la nueva máquina).
13. **Color de marca propio** en los botones principales (hoy usan el color de énfasis de Windows).

### P2
14. Desbloqueo con Windows Hello / DPAPI como opción, manteniendo la contraseña maestra.
15. Exportación de la documentación de una máquina a Markdown, sin contraseñas.
16. Proveedor Hyper-V.

## Verificación pendiente (antes de publicar 0.2)
| Qué | Cómo |
|---|---|
| Iniciar, apagar, suspender y abrir en VirtualBox | Con una VM desechable creada para la prueba, nunca con las tuyas sin permiso |
| VMware con una VM real (IP vía VMware Tools, snapshots, `.vmx` en carpeta propia) | VM de prueba o una tuya, con tu permiso |
| Bloqueo al bloquear Windows (Win+L) y por inactividad | Prueba manual guiada |
| Restaurar una copia y cambiar la contraseña maestra desde la interfaz | Script de UI Automation en modo portable |
| Tema claro completo, escalado al 125/150/200 % y varios monitores | Capturas en cada configuración |
| Windows 10 22H2 | VM de prueba |
| Ventana de bandeja, minimizar, instancia única y arranque con Windows | Prueba manual guiada |
| Rendimiento con 500 máquinas y 2.000 credenciales | Bóveda generada por prueba |

## Mantenimiento
- Actualizar los paquetes de prueba (xunit 2.5.3 → 2.9.x, coverlet 6.0 → 10.x). `dotnet list package --vulnerable`: sin vulnerabilidades a 2026-12-09.
- Revisión de licencias de las dependencias (MIT: CommunityToolkit.Mvvm, Konscious Argon2, Microsoft.Data.Sqlite, DI).

## Más adelante
- Proxmox VE, localización a otros idiomas, firma de código, auditoría de seguridad externa.
