# Conectar WIP Folders con Google Calendar

Se hace una sola vez. Es gratis. Los nombres de los botones pueden variar un poco según el idioma.

## 1. Crear el acceso en Google Cloud

1. Entra a <https://console.cloud.google.com> con tu cuenta y crea un proyecto, por ejemplo «WIP Folders».
2. En **API y servicios → Biblioteca**, busca **Google Calendar API** y pulsa **Habilitar**.
3. Abre **Google Auth Platform** (<https://console.cloud.google.com/auth>) y pulsa **Comenzar**:
   - Nombre de la aplicación: «WIP Folders», y tu correo.
   - Público: **Externo**.
4. En **Información de la marca**, completa la página principal (`https://atarax-systems.github.io/`), la política de
   privacidad (`https://atarax-systems.github.io/privacidad.html`) y el dominio autorizado (`atarax-systems.github.io`).
   Guarda. No subas un logotipo: obligaría a verificar la aplicación.
5. En **Público (Audience)**, pulsa **Publicar la aplicación**, para que quede **En producción**.
   No te saltes este paso: si queda «En prueba», Google retira el permiso cada 7 días.
6. En **Clientes (Clients)**, pulsa **Crear cliente**, elige **App de escritorio** y descarga el **JSON**.
   Ese archivo es privado: no lo compartas.

## 2. Conectar

1. En WIP Folders, abre la carpeta que quieres sincronizar y pulsa **Google → Conectar…**.
2. Elige el JSON descargado. Se abre Google en el navegador.
3. Como la aplicación es tuya y Google no la ha revisado, puede avisar que no está verificada.
   Comprueba que el nombre es el que pusiste y sigue por **Configuración avanzada → Ir a WIP Folders**.
4. Da el permiso. Solo alcanza a los calendarios que cree el programa, no a los demás.

Después puedes borrar el JSON: el programa guarda lo que necesita cifrado con tu usuario de Windows.

## 3. Activar las alarmas

Las tareas con hora avisan siempre 30 minutos antes: no hay que configurar nada.
Las de todo el día usan los avisos del calendario, que puede venir sin ninguno. En <https://calendar.google.com>:

1. **Configuración → WIP Tareas** (a la izquierda).
2. **Notificaciones de eventos de todo el día**: las de tareas sin hora, por ejemplo el mismo día a las 9:00.

En el celular, comprueba que la app Google Calendar muestra «WIP Tareas» y tiene permiso para notificar.

## Cómo funciona

- **Qué se envía:** las tareas pendientes con `dd:2026-12-31` (todo el día) o `dd:2026-12-31T14:30` (con hora):
  su texto, la fecha, la ruta de su `.wip` y el texto de la tarea madre.
- **Qué no:** las que llevan `#nocal`, o están bajo un encabezado con `#nocal`.
- **Cuándo:** unos segundos después de cada cambio, con WIP Folders abierto en esa carpeta.
- **Al completar o borrar una tarea,** su evento se quita.
- **De Google a tus `.wip`:** si mueves un evento de día u hora, cambia el `dd:` de su tarea. Se revisa cada 5 minutos y al volver
  a la ventana. El aviso permite deshacerlo, y antes se guarda una copia del archivo.
- **Si la fecha cambió en los dos lados,** queda la del `.wip`.
- **Lo demás no vuelve:** si cambias el título o borras el evento en Google, se restaura. La duración no se tiene en cuenta.
- **Una sola carpeta** (con sus subcarpetas) a la vez.
- **`id:xxxxxxxx`:** la marca que el programa agrega a cada tarea enviada. No la borres: sin ella, el evento se crea de nuevo.
- **Copias:** antes de conectar, y antes de cada cambio que venga de Google, los `.wip` se copian en `%LOCALAPPDATA%\WipFolders\respaldos`.
