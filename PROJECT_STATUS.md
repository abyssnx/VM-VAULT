# Estado del proyecto

Actualizado: 2026-12-29 · versión 0.8.1

## Verificado
- 0.8.1 (creador «Abyss» y aviso de aplicación sin firma): `dotnet test` en Linux, 125 pruebas superadas; tarjeta *Configuración → Acerca de* comprobada en Linux en modo portable. Instalador probado en una máquina de GitHub Actions (Windows Server 2025): la página del aviso se lee completa y avanza, el editor y la empresa del ejecutable son «Abyss», la aplicación instalada arranca y la desinstalación conserva `%LOCALAPPDATA%\VMVault`. No se ha probado en Windows 10/11 ni la actualización desde 0.8.0.
- 0.8.0 (barra lateral personalizable: mostrar, ocultar y reordenar todos los apartados): `SidebarLayoutTests` (orden guardado, nombres desconocidos o repetidos, apartados nuevos tras su vecino original, Configuración siempre visible, separadores por grupo, página inicial de reserva). Compilación y pruebas en el CI en Windows y Linux. El propietario confirmó el 2026-12-21 que todo funciona sin problemas antes de fusionar el PR 10, que ya incluía el ajuste de las ventanas a la pantalla (PR 9).
- Preparación para publicar (0.7.0): revisión de seguridad interna en [docs/revision-seguridad-2026-12.md](docs/revision-seguridad-2026-12.md) (2 correcciones: usuario SSH con `;` en Windows Terminal y entradas relativas del `PATH`; historial de Git sin secretos, con el correo personal en 4 commits pendiente de decisión). Licencia MIT, README ES/EN con descargas, CONTRIBUTING, plantillas y workflow de release. Las pruebas y el empaquetado se verifican en el CI del PR (en el entorno de esta sesión no había SDK de .NET). Los paquetes de macOS no se han probado en un Mac.
- 0.7.0 (apartado «Servidores» e inventario de Proxmox por API): CI en verde en Windows y Linux para el apartado; `ProxmoxTests` con respuestas HTTP simuladas (formato del token, solo GET, plantillas omitidas, errores 401/403/500 sin secreto, URL de consola, sincronización ligada a cada servidor que nunca borra fichas y conserva notas). Pruebas nuevas en `ServerTests` (construcción y validación de direcciones, IPv6, URL con credenciales, registro cifrado, migración v1 → v2, verificar una copia v1 sin modificarla).
- 0.7.0 (interfaz Avalonia): `dotnet test` en Linux, 74 pruebas superadas. Compilación sin avisos y publicación `win-x64` y `linux-x64` correctas. Interfaz probada **en Linux** (Xvfb, modo portable, bóveda de prueba): crear la bóveda, asistente de primer inicio, Inicio, alta de máquina manual y credencial, copia de contraseña (comprobada con `xclip`), borrado a los 20 s, respeto de una copia posterior, mostrar contraseña, Ctrl+K, Ctrl+L (limpia el portapapeles y oculta la ventana), contraseña incorrecta, Configuración, Copias, tema claro e instancia única.
  **Windows**: el propietario probó la build del CI (PR 5 + 6 + 7) en su equipo el 2026-12-10 y dio el visto bueno para publicar 0.7.0. No se han automatizado aún las pruebas de UI Automation sobre Avalonia.
- `dotnet test`: 37 pruebas superadas (espera progresiva de desbloqueo, compatibilidad con bóvedas de esquema v1 y rechazo de esquemas futuros, cifrado, vector RFC 9106, contraseña incorrecta, manipulación e intercambio de registros, rebaja de parámetros KDF, cambio de contraseña maestra, copia y verificación, bóveda bloqueada, rutas con espacios, inyección de argumentos, parsers de VBoxManage/VMX/vmrun, sincronización con máquinas movidas, clones y desaparecidas, CSV).
- Integración real de solo lectura con VirtualBox 7.2.4 (detección y listado).
- Detección real de VMware Workstation 17.6.4 (sin máquinas registradas en el equipo de pruebas).
- Interfaz probada en modo portable: creación y desbloqueo de bóveda, dashboard, listado, ficha, alta de credencial, copia de contraseña y limpieza del portapapeles (incluido respetar una copia posterior del usuario).
- 0.2.0 en modo portable (UI Automation): el autobloqueo cierra un diálogo abierto y muestra la pantalla de desbloqueo; la espera progresiva aparece tras 3 fallos; un valor fuera de rango (5000 min) se ajusta a 1440 con aviso; Ctrl+K copia contraseña y usuario y abre la ficha.
- 0.6.0: snapshots verificados con VMs desechables creadas y borradas para la prueba (VirtualBox: crear 2, cambiar RAM, restaurar → RAM y snapshot actual vuelven; VMware: .vmx sin discos, crear 2 y restaurar). Plantilla AD e informe de salud verificados en la interfaz con la bóveda de prueba. 54 pruebas.
- 0.5.0: detección real en este equipo: WSL 2.7.8.0 detectado (sin distribuciones propias, `docker-desktop` omitida); Docker instalado con el motor parado (se informa); barra lateral muestra VMware, VirtualBox y WSL y oculta Hyper-V (sin permiso) y Docker. Listado y acciones de WSL/Docker solo con pruebas simuladas.
- 0.4.0: desactivar VirtualBox oculta su apartado y sus máquinas en «Todas las máquinas» (UI Automation, modo portable). Hyper-V: script validado con el analizador de PowerShell y detección real en este equipo (responde «sin permiso»: el usuario no está en «Administradores de Hyper-V»); inventario y acciones solo con pruebas simuladas.
- 0.3.0 en modo portable (UI Automation): el asistente aparece tras el primer desbloqueo, el estilo «Técnico» + acento verde azulado se aplican y guardan; no vuelve a aparecer; ocultar secciones y el tamaño 110 % se aplican al momento sin perder la selección de la barra lateral; tema claro con el color de Windows.
- Actualización 0.1.0 → 0.2.0 con el instalador: misma carpeta, una sola entrada de desinstalación con versión 0.2.0; la desinstalación posterior elimina el programa y el acceso del menú Inicio. La conservación de la bóveda se apoya en que el instalador nunca escribe en `%LOCALAPPDATA%\VMVault` y en la prueba de compatibilidad de esquema; no se ha probado con una bóveda real instalada.
- Instalador: instalación silenciosa por usuario, arranque del ejecutable instalado, desinstalación conservando `%LOCALAPPDATA%\VMVault`.

## Incidencias corregidas en 0.2.0
- El `.gitignore` contenía el patrón `*.app`, que en Windows coincidía con `src/VMVault.App`: el código de la interfaz no estaba en el repositorio en 0.1.0 (los binarios publicados sí eran correctos). Corregido; CI compila ahora desde un clon limpio.

## Pendiente de verificar en uso real
- Apartado «Servidores» e inventario por API contra un Proxmox VE real (token PVEAuditor, certificado autofirmado, consola noVNC).
- Acciones iniciar/apagar/suspender contra máquinas reales (no se han ejecutado para no alterar las VMs del usuario).
- VMware con máquinas reales (IP vía VMware Tools, snapshots).
- Escalado DPI en monitores mixtos.
- Ajuste de ventanas a la pantalla (0.8.0): sin prueba automatizada ni capturas en cada escalado (125, 150 y 200 %).

## Limitaciones conocidas
- Linux (fase 1): sin bloqueo al bloquear la sesión, la inactividad solo cuenta la actividad en las ventanas de VM Vault, el portapapeles no se excluye de los gestores de historial y SSH/RDP no se abren desde la aplicación (los botones se ocultan). Son la fase 2. Se publica como AppImage y tar.gz desde la 0.7.0; no hay paquete .deb.
- macOS: se publica un paquete experimental, sin probar en un Mac real.
- Ejecutables sin firma digital.
- Notas Markdown sin vista previa renderizada.
- Mostrar o copiar una contraseña crea una cadena en memoria gestionada que no puede ponerse a cero (ver SECURITY.md).
- VMs de VMware cifradas: no se controlan (requerirían pasar la contraseña por línea de comandos).
