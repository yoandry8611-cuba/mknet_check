# Lista de verificación en Windows (sección 16 del documento de requisitos)

Marca cada punto. Si algo falla, anota el paso, lo que esperabas y lo que ocurrió (y el archivo `%LOCALAPPDATA%\MKnETchecK\logs\mknetcheck.log`).

## 0. Compilación e instalación
- [ ] `.\build.ps1` termina sin errores y existe `dist\MKnETchecK_Setup.exe` (o lo descargaste de GitHub Actions).
- [ ] El instalador se ejecuta en Windows 10 **y** 11, sin Visual Studio ni .NET previo.
- [ ] Ofrece: acceso directo de escritorio (opcional), inicio con Windows (opcional). Crea acceso directo en el menú Inicio.
- [ ] Se ve el ícono del logo en: ejecutable, ventana, barra de tareas, bandeja y desinstalador.

## 1. Bandeja del sistema
- [ ] Al abrir por primera vez (sin chequeadores) aparece la ventana principal.
- [ ] Cierra con la **X**: la ventana desaparece, el ícono sigue en la bandeja y **los recuadros siguen actualizándose**.
- [ ] Clic izquierdo en el ícono abre la ventana. Segundo lanzamiento del programa no abre otra instancia: despierta la ventana existente.
- [ ] Menú derecho: Abrir · Mostrar/Ocultar chequeadores · Pausar todos · Reanudar todos · Configuración · Salir — todos funcionan.
- [ ] **Salir** cierra del todo (no queda `MKnETchecK.exe` en el Administrador de tareas).
- [ ] Minimizada no aparece botón en la barra de tareas; los recuadros tampoco salen en Alt+Tab.

## 2. Comprobaciones reales (crea un chequeador de cada tipo)
- [ ] **ICMP** a tu router: ACTIVO, ms y pérdida 0 %. Desconecta el equipo/cable: pasa a INACTIVO.
- [ ] **TCP** `192.168.1.1:80` (o 443, 8291…): abierto → ACTIVO; puerto sin servicio → INACTIVO («cerrado»).
- [ ] **UDP** DNS: host = tu DNS, puerto 53 → ACTIVO. Un host sin servicio en el puerto → INACTIVO. Genérico a puerto sin respuesta → ACTIVO «abierto|filtrado».
- [ ] **HTTP** `http://emby.mk.net` (o la tuya): ACTIVO con código 200 y ms.
- [ ] **HTTPS** `https://media.mk.net`: con certificado autofirmado y validación estricta → INACTIVO con error de certificado; desmarcando «Validación estricta» → ACTIVO.
- [ ] El botón **Probar ahora** del editor da el mismo resultado.
- [ ] Intervalo predeterminado 3 s; cambiarlo a 10 s en un chequeador solo afecta a ese.

## 3. Recuadros flotantes
- [ ] Se ven redondeados, compactos, sobre el escritorio; arrastrar los mueve; la esquina inferior derecha cambia el tamaño.
- [ ] Muévelos a **otro monitor** (si tienes). Reinicia la aplicación: vuelven a la misma posición y tamaño.
- [ ] **Reinicia Windows**: la app arranca minimizada (si activaste inicio con Windows) y los recuadros reaparecen donde estaban.
- [ ] Desconecta un monitor, abre la app: los recuadros de ese monitor aparecen en el principal.
- [ ] Configuración → desmarcar *siempre visibles*: los recuadros quedan detrás de otras ventanas.
- [ ] Transparencia global y por chequeador funcionan.
- [ ] Mostrar/Ocultar todos (botón y bandeja) funciona; clic derecho → *Ocultar este recuadro* también.

## 4. Colores, íconos, información visible
- [ ] Cambia con el selector RGB: fondo, texto, borde, ícono y los 4 colores de estado. Vista previa en vivo. Cierra y reabre la app: se conservan.
- [ ] Biblioteca de 17 íconos; importa un PNG, un ICO y un **SVG**; aparecen en el recuadro.
- [ ] Marca/desmarca qué información se muestra: el recuadro se hace más compacto.

## 5. Sonidos
- [ ] Sonido predeterminado al pasar INACTIVO→ACTIVO y ACTIVO→INACTIVO (provoca la caída desconectando el destino).
- [ ] **No** se repite cada 3 s mientras el destino sigue caído.
- [ ] Elige un WAV y un MP3 propios, botón ▶ (vista previa) funciona; desactivar sonidos del chequeador; *Silenciar todos* global.
- [ ] Reiniciar la app conserva los sonidos elegidos.

## 6. Historial y estadísticas
- [ ] Clic derecho → *Historial*: eventos con fecha/hora, estado, respuesta y error; disponibilidad 24 h/7 d/30 d/total; tiempo activo/inactivo; caídas.
- [ ] Exportar eventos y muestras a CSV (abre bien en Excel). Borrar historial.

## 7. Configuración general
- [ ] Inicio con Windows ON/OFF (verifica en Administrador de tareas → Inicio).
- [ ] Comportamiento de la X (bandeja / salir / preguntar). Intervalo y timeout predeterminados se aplican a *nuevos* chequeadores.
- [ ] Exportar configuración → borra un chequeador → Importar (combinar y reemplazar) → vuelve todo, con íconos y sonidos.
- [ ] Restaurar valores predeterminados no borra tus chequeadores.

## 8. Estabilidad y recursos
- [ ] Crea ~50 chequeadores (duplica uno): CPU de MKnETchecK en reposo baja (normalmente < 2 %) y la memoria estable tras 30 min.
- [ ] Cae la red: los sonidos no se disparan en ráfaga y los avisos de Windows salen agrupados.
- [ ] Actualizar: instala una versión nueva encima: se conserva toda la configuración.
- [ ] Desinstalar: pregunta si borrar datos; elimina accesos directos e inicio automático.
