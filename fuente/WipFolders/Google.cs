using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace WipFolders
{
    /* Vencimientos ↔ Google Calendar. El HTML manda la lista completa de tareas pendientes con «dd:» y
       aquí se deja el calendario «WIP Tareas» igual que ella. Solo se tocan los eventos que creó este programa: llevan
       la propiedad privada wip=1 y wipId, el «id:xxxxxxxx» de la tarea en su .wip.
       De vuelta solo viene la fecha: wipFecha guarda la última enviada (y wipInstante, su momento exacto si tiene hora), así se
       sabe quién la cambió. Si solo cambió en Google, se le pasa al HTML; si cambió en los dos lados, vale la del .wip. */
    sealed class Google
    {
        // Solo los calendarios que cree este programa: con este permiso no puede ver los demás.
        const string Permiso = "https://www.googleapis.com/auth/calendar.app.created";
        const string Nombre = "WIP Tareas";
        const int MinutosAviso = 30;        // las tareas con hora avisan con esta antelación
        const string Descripcion = "Vencimientos de los .wip, con WIP Folders. Si mueves un evento, la fecha de su tarea cambia. Lo demás se edita en el .wip.";

        // Solo las pruebas las cambian (apuntan a un servidor falso).
        internal string UrlPermiso = "https://accounts.google.com/o/oauth2/v2/auth";
        internal string UrlClave = "https://oauth2.googleapis.com/token";
        internal string UrlRevocar = "https://oauth2.googleapis.com/revoke";
        internal string UrlApi = "https://www.googleapis.com/calendar/v3";
        internal Action<string> AbrirNavegador = u => Process.Start(new ProcessStartInfo(u) { UseShellExecute = true });

        static readonly HttpClient http = new HttpClient { Timeout = TimeSpan.FromSeconds(40) };
        readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        readonly SemaphoreSlim turno = new SemaphoreSlim(1);
        readonly string archivo;
        Dictionary<string, string> d;       // cliente, secreto, renovar, calendario, carpeta
        string acceso;
        DateTime venceAcceso;
        CancellationTokenSource conectando;

        public Google(string archivo) { this.archivo = archivo; Cargar(); }

        /* ---------- lo que se recuerda: cifrado para este usuario de Windows ---------- */
        void Cargar()
        {
            try
            {
                d = json.Deserialize<Dictionary<string, string>>(Encoding.UTF8.GetString(
                    ProtectedData.Unprotect(File.ReadAllBytes(archivo), null, DataProtectionScope.CurrentUser)));
            }
            catch { }       // aún no existe
            if (d == null) d = new Dictionary<string, string>();
        }

        void Guardar()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(archivo));
            File.WriteAllBytes(archivo, ProtectedData.Protect(Encoding.UTF8.GetBytes(json.Serialize(d)), null, DataProtectionScope.CurrentUser));
        }

        string Dato(string k) => d.TryGetValue(k, out var v) ? v : null;

        public object Estado(string raiz)
        {
            Cargar();
            return new Dictionary<string, object>
            {
                ["conectado"] = Dato("renovar") != null, ["configurado"] = Dato("cliente") != null,
                ["carpeta"] = Dato("carpeta"), ["activa"] = Activa(raiz)
            };
        }

        bool Activa(string raiz) => Dato("renovar") != null && string.Equals(Dato("carpeta"), raiz, StringComparison.OrdinalIgnoreCase);

        public void UsarCarpeta(string raiz)
        {
            Cargar();
            d["carpeta"] = raiz;
            Guardar();
        }

        /* ---------- permiso (OAuth 2.0 para programas de escritorio, con PKCE) ----------
           credencial: el JSON que se descarga de Google Cloud; null = la que ya se recuerda. */
        public async Task Conectar(string credencial, string raiz)
        {
            string cliente, secreto;
            if (credencial != null)
            {
                Dictionary<string, object> c = null;
                try { c = Dic(Dic(json.DeserializeObject(File.ReadAllText(credencial)))["installed"]); } catch { }
                cliente = Txt(c, "client_id");
                secreto = Txt(c, "client_secret");
                if (string.IsNullOrEmpty(cliente))
                    throw new ErrorArchivo("Error", Idioma.T("ese archivo no es una credencial de Google de tipo «App de escritorio».", "that file is not a Google credential of type “Desktop app”."));
            }
            else { Cargar(); cliente = Dato("cliente"); secreto = Dato("secreto"); }

            conectando?.Cancel();
            var cts = conectando = new CancellationTokenSource(TimeSpan.FromMinutes(5));
            var verificador = Azar(48);
            var estado = Azar(24);
            string reto;
            using (var sha = SHA256.Create()) reto = Base64Url(sha.ComputeHash(Encoding.ASCII.GetBytes(verificador)));
            var escucha = new TcpListener(IPAddress.Loopback, 0);
            escucha.Start();
            string codigo, vuelta;
            try
            {
                vuelta = "http://127.0.0.1:" + ((IPEndPoint)escucha.LocalEndpoint).Port;
                using (cts.Token.Register(() => escucha.Stop()))
                {
                    AbrirNavegador(UrlPermiso + "?" + Formulario(new Dictionary<string, string>
                    {
                        ["client_id"] = cliente, ["redirect_uri"] = vuelta, ["response_type"] = "code", ["scope"] = Permiso, ["state"] = estado,
                        ["code_challenge"] = reto, ["code_challenge_method"] = "S256", ["access_type"] = "offline", ["prompt"] = "consent"
                    }));
                    codigo = await EsperarCodigo(escucha, estado, cts.Token);
                }
            }
            finally { escucha.Stop(); }

            var datos = new Dictionary<string, string>
            {
                ["client_id"] = cliente, ["code"] = codigo, ["code_verifier"] = verificador,
                ["grant_type"] = "authorization_code", ["redirect_uri"] = vuelta
            };
            if (!string.IsNullOrEmpty(secreto)) datos["client_secret"] = secreto;
            var r = await PedirClave(datos);
            var renovar = Txt(r, "refresh_token");
            if (renovar == null) throw new ErrorArchivo("Error", Idioma.T("Google no dio un permiso duradero. Inténtalo otra vez.", "Google did not grant lasting access. Try again."));
            Cargar();
            acceso = null;
            d["cliente"] = cliente;
            if (string.IsNullOrEmpty(secreto)) d.Remove("secreto"); else d["secreto"] = secreto;
            d["renovar"] = renovar;
            d["carpeta"] = raiz;
            Guardar();
        }

        static async Task<string> EsperarCodigo(TcpListener escucha, string estado, CancellationToken fin)
        {
            while (true)
            {
                TcpClient c;
                try { c = await escucha.AcceptTcpClientAsync(); }
                catch (Exception) when (fin.IsCancellationRequested) { throw new ErrorArchivo("AbortError", Idioma.T("no se completó el permiso en el navegador.", "permission was not completed in the browser.")); }
                using (c)
                {
                    try
                    {
                        // El navegador puede abrir conexiones que no usa: a cada una se le da un momento.
                        var s = c.GetStream();
                        var buf = new byte[8192];
                        var n = 0;
                        var plazo = Task.Delay(3000);
                        while (n < buf.Length && Encoding.ASCII.GetString(buf, 0, n).IndexOf("\r\n", StringComparison.Ordinal) < 0)
                        {
                            var leer = s.ReadAsync(buf, n, buf.Length - n);
                            if (await Task.WhenAny(leer, plazo) != leer) { _ = leer.ContinueWith(t => t.Exception); n = 0; break; }
                            var k = await leer;
                            if (k == 0) break;
                            n += k;
                        }
                        var partes = Encoding.ASCII.GetString(buf, 0, n).Split('\r')[0].Split(' ');
                        if (partes.Length < 2 || partes[0] != "GET") continue;
                        var q = Consulta(partes[1]);
                        var bueno = q.TryGetValue("state", out var st) && st == estado;
                        var dado = bueno && q.TryGetValue("code", out var codigo) ? codigo : null;
                        var mensaje = !bueno ? Idioma.T("Nada que ver aquí.", "Nothing to see here.") : dado != null
                            ? Idioma.T("Listo: ya puedes cerrar esta pestaña y volver a WIP Folders.", "Done: you can close this tab and go back to WIP Folders.") : Idioma.T("No se dio el permiso. Puedes cerrar esta pestaña.", "Permission was not granted. You can close this tab.");
                        var cuerpo = Encoding.UTF8.GetBytes("<!DOCTYPE html><meta charset=utf-8><title>WIP Folders</title><p style=\"font:16px sans-serif;margin:3em\">" + mensaje);
                        var cab = Encoding.ASCII.GetBytes("HTTP/1.1 " + (bueno ? "200 OK" : "404 Not Found") +
                            "\r\nContent-Type: text/html; charset=utf-8\r\nConnection: close\r\nContent-Length: " + cuerpo.Length + "\r\n\r\n");
                        try { await s.WriteAsync(cab, 0, cab.Length); await s.WriteAsync(cuerpo, 0, cuerpo.Length); } catch (IOException) { }
                        if (dado != null) return dado;
                        if (bueno) throw new ErrorArchivo("AbortError", Idioma.T("no diste el permiso en Google.", "you did not grant permission in Google."));
                    }
                    catch (IOException) { }     // la conexión se cortó
                }
            }
        }

        static Dictionary<string, string> Consulta(string url)
        {
            var r = new Dictionary<string, string>();
            var i = url.IndexOf('?');
            if (i >= 0)
                foreach (var p in url.Substring(i + 1).Split('&'))
                {
                    var kv = p.Split(new[] { '=' }, 2);
                    if (kv.Length == 2) r[Uri.UnescapeDataString(kv[0])] = Uri.UnescapeDataString(kv[1].Replace('+', ' '));
                }
            return r;
        }

        /* Olvida el permiso (y lo retira en Google). El calendario y sus eventos quedan. */
        public async Task Desconectar()
        {
            Cargar();
            var clave = Dato("renovar");
            d.Remove("renovar");
            acceso = null;
            Guardar();
            if (clave == null) return;
            try { using (await http.PostAsync(UrlRevocar, new FormUrlEncodedContent(new Dictionary<string, string> { ["token"] = clave }))) { } }
            catch (Exception) { }       // sin red: aquí ya se olvidó
        }

        /* ---------- sincronizar ---------- */
        public sealed class Tarea
        {
            public string Id, Titulo, Detalle, Fecha, Hora;     // Fecha «AAAA-MM-DD»; Hora «HH:MM» o null: todo el día
            public string Momento => Hora == null ? Fecha : Fecha + "T" + Hora + ":00";
            public string Firma
            {
                get
                {
                    using (var sha = SHA256.Create())
                        return Base64Url(sha.ComputeHash(Encoding.UTF8.GetBytes(Titulo + "\n" + Detalle + "\n" + Momento +
                            (Hora == null ? "" : "\naviso " + MinutosAviso))));
                }
            }
        }

        /* parcial: hubo archivos que no se pudieron leer; no se borra nada. */
        public async Task<object> Sincronizar(string raiz, List<Tarea> tareas, string zona, bool parcial)
        {
            await turno.WaitAsync();
            try
            {
                Cargar();
                if (!Activa(raiz)) throw new ErrorArchivo("NotAllowedError", Idioma.T("esta carpeta no se sincroniza con Google Calendar.", "this folder is not synced with Google Calendar."));
                var pendientes = new Dictionary<string, Tarea>();
                foreach (var t in tareas) pendientes[t.Id] = t;
                int creados = 0, cambiados = 0, borrados = 0;
                var movidas = new List<object>();
                var conflictos = new List<string>();
                var eventos = await Eventos();
                await Describir();
                var ruta = "/calendars/" + Uri.EscapeDataString(Dato("calendario")) + "/events";
                // Si alguien copia un evento en Google, vale el más antiguo.
                foreach (var ev in eventos.OrderBy(x => Txt(x, "created"), StringComparer.Ordinal))
                {
                    if (Txt(ev, "recurringEventId") != null) continue;      // una repetición movida de un evento que se hizo periódico
                    var priv = Dic(Val(Dic(Val(ev, "extendedProperties")), "private"));
                    var id = Txt(priv, "wipId");
                    if (id != null && pendientes.TryGetValue(id, out var t))
                    {
                        pendientes.Remove(id);      // si hay otro evento de la misma tarea, sobra
                        var enGoogle = MomentoDe(ev);
                        if (enGoogle != null && enGoogle != t.Momento && Movido(ev, priv, enGoogle))
                        {
                            if (t.Momento == Txt(priv, "wipFecha"))
                            {
                                movidas.Add(new Dictionary<string, object>
                                {
                                    ["id"] = id, ["fecha"] = enGoogle.Substring(0, 10), ["hora"] = enGoogle.Length > 10 ? enGoogle.Substring(11, 5) : null
                                });
                                continue;       // se confirma en la próxima vuelta, cuando el .wip ya tenga esa fecha
                            }
                            conflictos.Add(id);
                        }
                        if (Igual(ev, priv, t)) continue;
                        await Llamar("PATCH", ruta + "/" + Uri.EscapeDataString(Txt(ev, "id")), Cuerpo(t, zona, true));
                        cambiados++;
                    }
                    else if (!parcial)
                    {
                        try { await Llamar("DELETE", ruta + "/" + Uri.EscapeDataString(Txt(ev, "id")), null); }
                        catch (ErrorGoogle ex) when (ex.Codigo == 404 || ex.Codigo == 410) { }
                        borrados++;
                    }
                }
                foreach (var t in pendientes.Values) { await Llamar("POST", ruta, Cuerpo(t, zona, false)); creados++; }
                return new Dictionary<string, object>
                    { ["total"] = tareas.Count, ["creados"] = creados, ["cambiados"] = cambiados, ["borrados"] = borrados,
                      ["movidas"] = movidas, ["conflictos"] = conflictos };
            }
            catch (HttpRequestException) { throw new ErrorArchivo("NetworkError", Idioma.T("no hay conexión con Google.", "no connection to Google.")); }
            catch (TaskCanceledException) { throw new ErrorArchivo("NetworkError", Idioma.T("Google no responde.", "Google is not responding.")); }
            finally { turno.Release(); }
        }

        /* Los eventos de este programa; crea el calendario si falta (la primera vez, o si se borró). */
        async Task<List<Dictionary<string, object>>> Eventos()
        {
            if (Dato("calendario") != null)
                try { return await ListarEventos(); }
                catch (ErrorGoogle ex) when (ex.Codigo == 404 || ex.Codigo == 410) { }
            var c = await Llamar("POST", "/calendars", new Dictionary<string, object>
                { ["summary"] = Nombre, ["description"] = Descripcion });
            d["descripcion"] = Descripcion;
            d["calendario"] = Txt(c, "id");
            Guardar();
            return new List<Dictionary<string, object>>();
        }

        async Task<List<Dictionary<string, object>>> ListarEventos()
        {
            var lista = new List<Dictionary<string, object>>();
            string pagina = null;
            do
            {
                var r = await Llamar("GET", "/calendars/" + Uri.EscapeDataString(Dato("calendario")) + "/events?maxResults=2500&privateExtendedProperty=wip%3D1" +
                    (pagina == null ? "" : "&pageToken=" + Uri.EscapeDataString(pagina)), null);
                if (Val(r, "items") is IEnumerable items) foreach (var x in items) lista.Add(Dic(x));
                pagina = Txt(r, "nextPageToken");
            } while (pagina != null);
            return lista;
        }

        /* El calendario de una versión anterior dice otra cosa. */
        async Task Describir()
        {
            if (Dato("descripcion") == Descripcion) return;
            try { await Llamar("PATCH", "/calendars/" + Uri.EscapeDataString(Dato("calendario")), new Dictionary<string, object> { ["description"] = Descripcion }); }
            catch (ErrorGoogle) { }         // es solo un texto
            d["descripcion"] = Descripcion;
            Guardar();
        }

        static bool Comienzo(Dictionary<string, object> ev, out DateTimeOffset f) =>
            DateTimeOffset.TryParse(Txt(Dic(Val(ev, "start")), "dateTime"), CultureInfo.InvariantCulture, DateTimeStyles.None, out f);

        /* Cuándo es el evento, como Tarea.Momento y en la hora de este computador; null si no se entiende. */
        static string MomentoDe(Dictionary<string, object> ev) =>
            Comienzo(ev, out var f) ? f.LocalDateTime.ToString("yyyy-MM-dd'T'HH:mm':00'", CultureInfo.InvariantCulture) : Txt(Dic(Val(ev, "start")), "date");

        /* ¿Está en otro momento que el que se le envió? Con hora se compara el instante: cambiar la zona horaria del computador no es moverlo. */
        static bool Movido(Dictionary<string, object> ev, Dictionary<string, object> priv, string momento)
        {
            var enviado = Txt(priv, "wipFecha");
            if (enviado == null) return false;
            var instante = Txt(priv, "wipInstante");
            if (!string.IsNullOrEmpty(instante) && Comienzo(ev, out var f)) return Instante(f) != instante;
            return momento != enviado;
        }

        static string Instante(DateTimeOffset f) => f.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm'Z'", CultureInfo.InvariantCulture);

        static bool Igual(Dictionary<string, object> ev, Dictionary<string, object> priv, Tarea t)
        {
            if (Txt(priv, "wipFirma") != t.Firma || Txt(ev, "summary") != t.Titulo) return false;
            var ini = Dic(Val(ev, "start"));
            if (t.Hora == null) return Txt(ini, "date") == t.Fecha;
            return DateTimeOffset.TryParse(Txt(ini, "dateTime"), CultureInfo.InvariantCulture, DateTimeStyles.None, out var f)
                && f == new DateTimeOffset(DateTime.Parse(t.Momento, CultureInfo.InvariantCulture));
        }

        /* Al cambiar un evento, lo que ya no lleva (la fecha, o la hora) se manda vacío para que se quite. */
        static Dictionary<string, object> Cuerpo(Tarea t, string zona, bool cambio)
        {
            var f = DateTime.Parse(t.Momento, CultureInfo.InvariantCulture);
            Dictionary<string, object> Punto(DateTime x)
            {
                var p = new Dictionary<string, object>();
                if (t.Hora == null) p["date"] = x.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                else { p["dateTime"] = x.ToString("yyyy-MM-dd'T'HH:mm:ss", CultureInfo.InvariantCulture); p["timeZone"] = zona; }
                if (cambio)
                    foreach (var k in t.Hora == null ? new[] { "dateTime", "timeZone" } : new[] { "date" }) p[k] = null;
                return p;
            }
            // Con hora, un aviso propio; todo el día, los que tenga el calendario (la lista vacía quita el que hubiera).
            var avisos = new Dictionary<string, object>
            {
                ["useDefault"] = t.Hora == null,
                ["overrides"] = t.Hora == null ? new object[0]
                    : new object[] { new Dictionary<string, object> { ["method"] = "popup", ["minutes"] = MinutosAviso } }
            };
            return new Dictionary<string, object>
            {
                ["reminders"] = avisos,
                ["summary"] = t.Titulo, ["description"] = t.Detalle, ["transparency"] = "transparent",      // no marca «ocupado»
                ["start"] = Punto(f), ["end"] = Punto(t.Hora == null ? f.AddDays(1) : f.AddMinutes(30)),
                ["extendedProperties"] = new Dictionary<string, object>
                {
                    ["private"] = new Dictionary<string, object> { ["wip"] = "1", ["wipId"] = t.Id, ["wipFirma"] = t.Firma, ["wipFecha"] = t.Momento,
                        ["wipInstante"] = t.Hora == null ? "" : Instante(new DateTimeOffset(f)) }
                }
            };
        }

        /* ---------- peticiones ---------- */
        sealed class ErrorGoogle : Exception
        {
            public readonly int Codigo;
            public ErrorGoogle(int codigo, string mensaje) : base(mensaje) { Codigo = codigo; }
        }

        async Task<Dictionary<string, object>> PedirClave(Dictionary<string, string> datos)
        {
            using (var r = await http.PostAsync(UrlClave, new FormUrlEncodedContent(datos)))
            {
                Dictionary<string, object> x = null;
                try { x = Dic(json.DeserializeObject(await r.Content.ReadAsStringAsync())); } catch (ArgumentException) { }
                if (r.IsSuccessStatusCode && x != null) return x;
                if (Txt(x, "error") == "invalid_grant") throw new ErrorArchivo("GoogleSinPermiso", Idioma.T("el permiso de Google caducó o se retiró. Vuelve a conectar.", "Google access expired or was revoked. Connect again."));
                throw new ErrorArchivo("Error", Idioma.T("Google respondió: ", "Google replied: ") + (Txt(x, "error_description") ?? Txt(x, "error") ?? ((int)r.StatusCode).ToString()));
            }
        }

        async Task RenovarAcceso()
        {
            if (acceso != null && DateTime.UtcNow < venceAcceso) return;
            var datos = new Dictionary<string, string>
                { ["client_id"] = Dato("cliente"), ["refresh_token"] = Dato("renovar"), ["grant_type"] = "refresh_token" };
            if (Dato("secreto") != null) datos["client_secret"] = Dato("secreto");
            var r = await PedirClave(datos);
            acceso = Txt(r, "access_token");
            venceAcceso = DateTime.UtcNow.AddSeconds(Convert.ToDouble(Val(r, "expires_in") ?? 3600) - 120);
        }

        async Task<Dictionary<string, object>> Llamar(string metodo, string ruta, object cuerpo)
        {
            for (var intento = 0; ; intento++)
            {
                await RenovarAcceso();
                int codigo;
                string texto;
                using (var p = new HttpRequestMessage(new HttpMethod(metodo), UrlApi + ruta))
                {
                    p.Headers.TryAddWithoutValidation("Authorization", "Bearer " + acceso);
                    if (cuerpo != null) p.Content = new StringContent(json.Serialize(cuerpo), Encoding.UTF8, "application/json");
                    using (var r = await http.SendAsync(p))
                    {
                        codigo = (int)r.StatusCode;
                        texto = await r.Content.ReadAsStringAsync();
                    }
                }
                if (codigo < 300) return texto.Length == 0 ? null : Dic(json.DeserializeObject(texto));
                if (codigo == 401 && intento == 0) { acceso = null; continue; }
                // Crear no se repite ante un 5xx: pudo haberse creado, y en la próxima vuelta se sabrá.
                var deprisa = codigo == 429 || (codigo == 403 && texto.IndexOf("ateLimitExceeded", StringComparison.Ordinal) >= 0);
                if (intento < 4 && (deprisa || (codigo >= 500 && metodo != "POST"))) { await Task.Delay(1000 << intento); continue; }
                Dictionary<string, object> x = null;
                try { x = Dic(Val(Dic(json.DeserializeObject(texto)), "error")); } catch (ArgumentException) { }
                throw new ErrorGoogle(codigo, Idioma.T("Google respondió: ", "Google replied: ") + (Txt(x, "message") ?? codigo.ToString()));
            }
        }

        static Dictionary<string, object> Dic(object x) => x as Dictionary<string, object>;
        static object Val(Dictionary<string, object> m, string k) => m != null && m.TryGetValue(k, out var v) ? v : null;
        static string Txt(Dictionary<string, object> m, string k) => Val(m, k) as string;

        static string Azar(int n)
        {
            var b = new byte[n];
            using (var g = RandomNumberGenerator.Create()) g.GetBytes(b);
            return Base64Url(b);
        }
        static string Base64Url(byte[] b) => Convert.ToBase64String(b).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        static string Formulario(Dictionary<string, string> x)
        {
            var s = new List<string>();
            foreach (var kv in x) s.Add(Uri.EscapeDataString(kv.Key) + "=" + Uri.EscapeDataString(kv.Value));
            return string.Join("&", s);
        }
    }
}
