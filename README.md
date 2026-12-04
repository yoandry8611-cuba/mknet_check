# MKnETchecK

Monitor de conectividad para Windows 10/11 con **recuadros flotantes** sobre el escritorio. Comprueba dispositivos, servidores, puertos y páginas web (ICMP, TCP, UDP, HTTP, HTTPS) cada 3 segundos (configurable por chequeador), avisa con sonidos solo cuando cambia el estado y guarda historial y estadísticas de disponibilidad.

C# · .NET 8 · WPF (tema oscuro, acento rojo/naranja) · SQLite · instalador Inno Setup.

---

## Estado real del proyecto (léelo primero)

Este proyecto se desarrolló en un entorno **Linux sin Windows**. Por eso:

| Parte | Estado |
|---|---|
| Motor de monitorización (ICMP, TCP, UDP con sondas DNS/NTP/SNMP/STUN, HTTP, HTTPS con certificados autofirmados) | ✅ **Compilado y probado con conexiones reales** (51 pruebas, ver `tests/`) |
| Máquina de estados, intervalo tras cada ciclo, sin solapamientos, pausa/reanudar, 300 chequeadores simultáneos | ✅ **Probado** |
| Persistencia (chequeadores, colores, posiciones, sonidos, ajustes), historial, disponibilidad, CSV, recuperación tras cierre inesperado | ✅ **Probado contra SQLite real** (18 pruebas) |
| Interfaz WPF, bandeja del sistema, recuadros flotantes, sonidos, inicio con Windows | ⚠️ **Escrito pero NO compilado ni ejecutado** (requiere Windows) |
| Instalador `MKnETchecK_Setup.exe` y `MKnETchecK.exe` | ⚠️ **No generados aquí**; se generan con `build.ps1` o con GitHub Actions |

Es posible que la primera compilación en Windows muestre algún error menor en la parte de interfaz. Si ocurre, copia el mensaje completo y se corrige. Para verificar tú mismo cada función usa **`docs/PRUEBAS.md`**.

---

## Obtener el instalador (sin Visual Studio)

### Opción A — GitHub Actions (no instalas nada)
1. Crea un repositorio en GitHub y sube esta carpeta.
2. Pestaña **Actions → Build MKnETchecK → Run workflow**.
3. Descarga el artefacto **MKnETchecK-Windows**: contiene `MKnETchecK_Setup.exe` y la versión portable.
4. Si subes una etiqueta `v1.0.0`, además se crea un *Release* con los archivos.

### Opción B — En un Windows con PowerShell
```powershell
winget install Microsoft.DotNet.SDK.8
winget install JRSoftware.InnoSetup
cd MKnETchecK
.\build.ps1
```
Resultado:
- `publish\win-x64\MKnETchecK.exe` — la aplicación (autocontenida: no necesita .NET instalado)
- `dist\MKnETchecK_Setup.exe` — el instalador
- `dist\MKnETchecK_portable_win-x64.zip` — versión portable

`.\build.ps1 -SkipTests` omite las pruebas; `-Version 1.2.0` fija la versión.

### Opción C — Visual Studio / Rider
Abre `MKnETchecK.sln`, proyecto de inicio `MKnETchecK.App`.

---

## Instalación y uso

El instalador (Windows 10/11 x64) permite elegir: instalar solo para tu usuario (sin administrador) o para todos, acceso directo en el escritorio (opcional), acceso directo en el menú Inicio, **iniciar con Windows** (opcional) y desinstalador funcional. Las actualizaciones conservan tu configuración porque los datos viven en `%LOCALAPPDATA%\MKnETchecK`, fuera de la carpeta de instalación.

- **Bandeja del sistema:** MKnETchecK arranca minimizada en la bandeja (la primera vez, sin chequeadores, muestra la ventana). Clic en el ícono = abrir. Clic derecho: *Abrir · Mostrar/Ocultar chequeadores · Pausar todos · Reanudar todos · (Silenciar) · Configuración · Salir*.
- **La X no cierra la aplicación:** minimiza a la bandeja (configurable: salir o preguntar). La salida definitiva es *bandeja → Salir*.
- **Recuadros:** arrastra para mover (cualquier monitor), esquina inferior derecha para cambiar el tamaño, doble clic para editar, clic derecho para el menú. Posición y tamaño se guardan solos.
- **Nuevo chequeador:** botón *Nuevo chequeador*. Pestañas General / Apariencia / Sonidos con vista previa en vivo y botón **Probar ahora**.

### Tipos de comprobación
| Tipo | Qué hace |
|---|---|
| ICMP | Ping, tiempo en ms y pérdida de paquetes (ventana móvil de las últimas 20 comprobaciones). |
| TCP | Conexión al puerto: abierto / cerrado (rechazado) / sin respuesta (timeout), con tiempo de conexión. |
| UDP | **Sondas de protocolo** (DNS, NTP, SNMP v1, STUN; *Auto* elige por puerto): se envía una petición válida y se exige respuesta válida. **Genérica:** datagrama propio (hex opcional); respuesta = abierto, «puerto inalcanzable» ICMP = cerrado, **silencio = abierto\|filtrado (no concluyente), nunca «cerrado»**. |
| HTTP / HTTPS | GET con código esperado (`200`, `200-299`, `2xx`, `200,301`, `any`), redirecciones opcionales, tiempo de respuesta. HTTPS: validación estricta o aceptar autofirmados, errores SSL/TLS descritos y días de validez del certificado. Cada comprobación abre conexión nueva para medir DNS+TCP+TLS reales. |

### Decisiones de diseño que conviene conocer
- **Fallos para marcar INACTIVO (predeterminado 2):** un único paquete perdido no hace sonar la alarma. Ponlo en 1 para reacción inmediata (por chequeador).
- **COMPROBANDO** se muestra al empezar y cuando una comprobación tarda más de ~0,4 s; no parpadea en amarillo cada 3 s.
- **Sonidos y avisos** solo en cambios reales ACTIVO↔INACTIVO. La primera determinación tras arrancar no suena. Si caen muchos equipos a la vez, el mismo sonido no se repite en ráfaga y los avisos de Windows se agrupan.
- **Las comprobaciones HTTP(S) no usan el proxy del sistema**, para medir la conectividad directa.
- Los íconos y sonidos importados se **copian** a la carpeta de datos; la exportación de configuración los incluye.
- Si un monitor desaparece, los recuadros que estaban en él se traen al monitor principal.

### Datos
`%LOCALAPPDATA%\MKnETchecK\` → `mknetcheck.db` (SQLite: chequeadores, ajustes, historial), `icons\`, `sounds\`, `logs\`. *Configuración → Exportar/Importar* genera un `.mknc.json` portable.

---

## Arquitectura

```
src/
  MKnETchecK.Core   (net8.0, sin dependencias)  Modelos, comprobaciones (ICheck) y MonitorEngine
  MKnETchecK.Data   (net8.0 + SQLite)           DataStore, HistoryRecorder, CSV
  MKnETchecK.App    (net8.0-windows, WPF)       Interfaz, bandeja, recuadros, sonidos, inicio con Windows
tests/
  MKnETchecK.SelfTest   Conectividad real: ICMP/TCP/UDP/HTTP/HTTPS + motor + escala (300 chequeadores)
  MKnETchecK.DataTest   Persistencia e historial contra SQLite real
installer/              Script Inno Setup, ícono y gráficos del asistente
```

- **Motor independiente de la UI:** un bucle `async` por chequeador (sin hilo dedicado), un semáforo global limita las comprobaciones simultáneas (predeterminado 100), toda espera es cancelable y cada comprobación tiene su tiempo máximo. Los eventos se disparan en el ThreadPool y la UI los marca al hilo de interfaz.
- **Intervalo tras cada ciclo:** el siguiente ciclo se programa cuando termina el anterior; nunca hay dos comprobaciones simultáneas del mismo chequeador.
- **Historial eficiente:** cambios de estado al instante; resultados agregados por minuto en memoria y volcados cada 15 s (100 chequeadores a 3 s no generan miles de filas). Retención configurable.
- **Medido (Linux):** 300 chequeadores TCP a 1 s → ~0,5 s de CPU cada 6 s y +8 MB de memoria gestionada.

## Compilar solo el motor y ejecutar las pruebas (cualquier SO con .NET 8)
```
dotnet run --project tests/MKnETchecK.SelfTest -c Release
dotnet run --project tests/MKnETchecK.DataTest -c Release     # Windows/CI: usa Microsoft.Data.Sqlite
```
(En Linux, `DataTest` usa un adaptador de prueba sobre `libsqlite3`: `-p:UseSqliteShim=true`.)

## Licencias de componentes
ModernWpfUI (MIT) · SharpVectors (BSD-3) · Microsoft.Data.Sqlite (MIT) · Inno Setup (licencia propia gratuita).
