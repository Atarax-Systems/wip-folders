using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

namespace WipFolders
{
    static class Programa
    {
        [STAThread]
        static int Main(string[] args)
        {
            // La DLL administrada de WebView2 va incrustada: se carga desde el recurso antes de usarla.
            AppDomain.CurrentDomain.AssemblyResolve += (s, e) =>
                new AssemblyName(e.Name).Name == "Microsoft.Web.WebView2.Core" ? Assembly.Load(Recurso("wv2-core.dll")) : null;
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            if (args.Length == 2 && args[0] == "--nuevo") return NuevoWip.Crear(args[1]);
            if (args.Length == 3 && args[0] == "--tarea") return NuevaTarea.Crear(args[1], args[2]);
            return Iniciar(args.Length > 0 ? args[0] : null);
        }

        /* Qué carpeta se muestra:
             WipFolders.exe archivo.wip   la del archivo (doble clic en el Explorador)
             WipFolders.exe carpeta       esa
             WipFolders.exe               si el HTML está a su lado, la del .exe; si no (instalado), la última usada o la que se elija */
        [MethodImpl(MethodImplOptions.NoInlining)]
        static int Iniciar(string destino)
        {
            string raiz, archivo = null;
            var instalado = true;
            if (destino != null)
            {
                destino = destino.Trim('"');
                if (destino.EndsWith(":")) destino += "\\";
                if (Directory.Exists(destino)) raiz = destino;
                else if (File.Exists(destino)) { archivo = Path.GetFullPath(destino); raiz = Path.GetDirectoryName(archivo); }
                else
                {
                    MessageBox.Show(Idioma.T("No existe:\n\n", "Not found:\n\n") + destino, "WIP Folders", MessageBoxButtons.OK, MessageBoxIcon.Error);
                    return 1;
                }
            }
            else if (File.Exists(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, Ventana.Html)))
            {
                raiz = AppDomain.CurrentDomain.BaseDirectory;
                instalado = false;
            }
            else
            {
                raiz = Ventana.UltimaCarpeta() ?? SelectorCarpeta.Pedir(IntPtr.Zero, Idioma.T("WIP Folders: elige la carpeta de tus tareas", "WIP Folders: choose your tasks folder"), null);
                if (raiz == null) return 0;
            }
            raiz = Ventana.Normalizar(raiz);
            // Una sola ventana por carpeta: si ya está abierta, pasa al frente.
            var turno = Turno.Tomar(raiz);
            if (turno == null) return 0;
            Application.Run(new Ventana(raiz, archivo, instalado, turno));
            return 0;
        }

        internal static byte[] Recurso(string nombre)
        {
            using (var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(nombre))
            using (var m = new MemoryStream())
            {
                s.CopyTo(m);
                return m.ToArray();
            }
        }
    }

    /// <summary>Error con nombre, para que el HTML lo reciba como los de la File System Access API.</summary>
    sealed class ErrorArchivo : Exception
    {
        public string Nombre { get; }
        public ErrorArchivo(string nombre, string mensaje) : base(mensaje) { Nombre = nombre; }
    }

    /// <summary>Marca de «esta carpeta ya está abierta en una ventana». Tomar devuelve null si otra ventana la tiene, y le pide
    /// que pase al frente.</summary>
    static class Turno
    {
        public static readonly int Mensaje = (int)RegisterWindowMessage("WipFolders.Mostrar");

        public static int Huella(string raiz)
        {
            var h = 2166136261u;
            foreach (var c in raiz.ToLowerInvariant()) h = unchecked((h ^ c) * 16777619u);
            return (int)(h & 0x7FFFFFFF);
        }

        public static System.Threading.Mutex Tomar(string raiz)
        {
            var m = new System.Threading.Mutex(false, "WipFolders." + Huella(raiz), out var nuevo);
            if (nuevo) return m;
            m.Dispose();
            AllowSetForegroundWindow(-1);
            PostMessage((IntPtr)0xFFFF, (uint)Mensaje, (IntPtr)Huella(raiz), IntPtr.Zero);
            return null;
        }

        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern uint RegisterWindowMessage(string nombre);
        [DllImport("user32.dll")] static extern bool PostMessage(IntPtr ventana, uint mensaje, IntPtr w, IntPtr l);
        [DllImport("user32.dll")] static extern bool AllowSetForegroundWindow(int proceso);
    }

    /// <summary>El cuadro de Windows para elegir una carpeta (el de .NET Framework es el árbol antiguo).</summary>
    static class SelectorCarpeta
    {
        public static string Pedir(IntPtr dueno, string titulo, string inicial)
        {
            var d = (IFileDialog)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("DC1C5A9C-E88A-4dde-A5A1-60F82A20AEF7")));
            try
            {
                d.GetOptions(out var op);
                d.SetOptions(op | 0x20 | 0x40 | 0x8);        // PICKFOLDERS, FORCEFILESYSTEM, NOCHANGEDIR
                d.SetTitle(titulo);
                var iid = typeof(IShellItem).GUID;
                if (SHCreateItemFromParsingName(inicial, IntPtr.Zero, ref iid, out var item) == 0) d.SetFolder(item);
                var hr = d.Show(dueno);
                if (hr == unchecked((int)0x800704C7)) return null;      // cancelado
                Marshal.ThrowExceptionForHR(hr);
                d.GetResult(out var elegido);
                elegido.GetDisplayName(0x80058000, out var ruta);       // ruta en disco
                return ruta;
            }
            finally { Marshal.ReleaseComObject(d); }
        }

        [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
        static extern int SHCreateItemFromParsingName(string ruta, IntPtr pbc, ref Guid iid, out IShellItem item);

        // Los métodos van en el orden de la interfaz de Windows; los que no se usan solo ocupan su lugar.
        [ComImport, Guid("42f85136-db7e-439c-85f1-e4075d135fc8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IFileDialog
        {
            [PreserveSig] int Show(IntPtr dueno);
            void SetFileTypes(uint n, IntPtr tipos);
            void SetFileTypeIndex(uint i);
            void GetFileTypeIndex(out uint i);
            void Advise(IntPtr avisos, out uint cookie);
            void Unadvise(uint cookie);
            void SetOptions(uint op);
            void GetOptions(out uint op);
            void SetDefaultFolder(IShellItem item);
            void SetFolder(IShellItem item);
            void GetFolder(out IShellItem item);
            void GetCurrentSelection(out IShellItem item);
            void SetFileName([MarshalAs(UnmanagedType.LPWStr)] string nombre);
            void GetFileName([MarshalAs(UnmanagedType.LPWStr)] out string nombre);
            void SetTitle([MarshalAs(UnmanagedType.LPWStr)] string titulo);
            void SetOkButtonLabel([MarshalAs(UnmanagedType.LPWStr)] string texto);
            void SetFileNameLabel([MarshalAs(UnmanagedType.LPWStr)] string texto);
            void GetResult(out IShellItem item);
        }

        [ComImport, Guid("43826d1e-e718-42ee-bc55-a1e261c37bfe"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellItem
        {
            void BindToHandler(IntPtr pbc, ref Guid bhid, ref Guid riid, out IntPtr ppv);
            void GetParent(out IShellItem item);
            void GetDisplayName(uint forma, [MarshalAs(UnmanagedType.LPWStr)] out string nombre);
        }
    }

    sealed class Ventana : Form
    {
        internal const string Html = "wip-folders.html";
        const string Host = "wip.example";     // reservado: con «.local», WebView2 busca el nombre en la red y tarda 2 s

        string raiz;                // la carpeta que se muestra; sin «\\» final, salvo la raíz de un disco
        string archivo;             // el .wip con que se abrió, hasta que el HTML lo sabe
        readonly bool instalado;    // false: el .exe suelto junto a su HTML, que muestra su propia carpeta
        readonly string datos;      // el cargador y los datos de WebView2
        System.Threading.Mutex turno;
        static string DatosUsuario => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WipFolders");
        static string ArchivoUltima => Path.Combine(DatosUsuario, "ultima.txt");
        string Prefijo => raiz.EndsWith("\\") ? raiz : raiz + "\\";
        readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        Preferencias preferencias;
        readonly Google google = new Google(Path.Combine(DatosUsuario, "google.dat"));
        string guionPreferencias;   // el que se las da al HTML al cargarse
        Task<Lectura.Resultado> lectura;   // la primera lectura de la carpeta, adelantada mientras arranca WebView2
        /* Accesos directos. La carpeta se lee sin seguirlos y el HTML pide después cada uno («leerAcceso»), que se puede
           ignorar a medio camino («ignorarAcceso»). Todo se descarta al volver a leer la carpeta («parar» corta lo pendiente). */
        System.Threading.CancellationTokenSource parar;
        Dictionary<string, string> accesos = Mapa();       // ruta relativa (con «\») → destino, de todos los encontrados
        Dictionary<string, string> enlaces = Mapa();       // lo mismo, de los ya leídos: Resolver() y Relativa() los usan
        List<string> seguidas = new List<string>();        // la raíz y las carpetas de los accesos leídos (con «\» final)
        readonly Dictionary<string, System.Threading.CancellationTokenSource> recorriendo =
            new Dictionary<string, System.Threading.CancellationTokenSource>(StringComparer.OrdinalIgnoreCase);
        readonly List<FileSystemWatcher> vigiasEnlaces = new List<FileSystemWatcher>();
        static Dictionary<string, string> Mapa() => new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        bool leida;                 // el HTML ya recibió la carpeta: se le pueden mandar cambios
        CoreWebView2Controller controlador;
        CoreWebView2 web;
        FileSystemWatcher vigia, vigiaCarpetas;
        readonly Timer espera = new Timer { Interval = 400 };
        readonly HashSet<string> nuevos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        readonly HashSet<string> cambiados = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        internal static string Normalizar(string carpeta)
        {
            carpeta = Path.GetFullPath(carpeta);
            return carpeta.Length > 3 ? carpeta.TrimEnd('\\') : carpeta;
        }

        internal static string UltimaCarpeta()
        {
            try { var r = File.ReadAllText(ArchivoUltima).Trim(); return Directory.Exists(r) ? r : null; }
            catch { return null; }
        }

        void RecordarCarpeta()
        {
            if (!instalado) return;
            try { Directory.CreateDirectory(DatosUsuario); File.WriteAllText(ArchivoUltima, raiz); } catch { }     // solo es comodidad
        }

        public Ventana(string raiz, string archivo, bool instalado, System.Threading.Mutex turno)
        {
            this.raiz = raiz;
            this.archivo = archivo;
            this.instalado = instalado;
            this.turno = turno;
            datos = instalado ? DatosUsuario : Path.Combine(raiz, ".wip-folders");
            Text = "WIP Folders";
            Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
            StartPosition = FormStartPosition.Manual;
            var area = Screen.PrimaryScreen.WorkingArea;
            Size = new Size(Math.Min(1280, area.Width - 80), Math.Min(860, area.Height - 80));
            Location = new Point(area.Left + (area.Width - Width) / 2, area.Top + (area.Height - Height) / 2);
            BackColor = Color.FromArgb(250, 250, 249);
            espera.Tick += (s, e) => EnviarCambios();
        }

        protected override async void OnLoad(EventArgs e)
        {
            base.OnLoad(e);
            if (!instalado && !File.Exists(Path.Combine(raiz, Html)))
            {
                MessageBox.Show(this, string.Format(Idioma.T("No se encontró «{0}» junto a WipFolders.exe, en:\n\n{1}\n\nEl programa muestra ese archivo: deja los dos en la misma carpeta.", "“{0}” was not found next to WipFolders.exe, in:\n\n{1}\n\nThe program shows that file: keep both in the same folder."), Html, raiz), "WIP Folders",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                Close();
                return;
            }
            try
            {
                Vigilar();              // antes de leer, para no perder ningún cambio
                var carpeta = raiz;
                lectura = EmpezarLectura(carpeta);
                PrepararDatos();
                preferencias = new Preferencias(Path.Combine(datos, "preferencias.json"));
                Idioma.Archivo = Path.Combine(datos, "preferencias.json");
                CoreWebView2Environment.SetLoaderDllFolderPath(datos);
                var entorno = await CoreWebView2Environment.CreateAsync(null, Path.Combine(datos, "WebView2"));
                controlador = await entorno.CreateCoreWebView2ControllerAsync(Handle);
                controlador.DefaultBackgroundColor = BackColor;
                controlador.Bounds = ClientRectangle;
                controlador.ZoomFactor = 1.1;   // abre al 110 %; Ctrl+rueda lo sigue cambiando
                web = controlador.CoreWebView2;
                web.Settings.IsStatusBarEnabled = false;
                web.Settings.IsZoomControlEnabled = true;
                DialogoPagina.Conectar(web, this);
                web.SetVirtualHostNameToFolderMapping(Host, instalado ? Path.Combine(datos, "pagina") : raiz, CoreWebView2HostResourceAccessKind.Deny);
                web.WebMessageReceived += AlRecibirMensaje;
                web.DocumentTitleChanged += (s, a) => Text = string.IsNullOrEmpty(web.DocumentTitle) ? "WIP Folders" : web.DocumentTitle;
                web.NewWindowRequested += (s, a) => { a.Handled = true; AbrirFuera(a.Uri); };
                web.NavigationStarting += (s, a) =>
                {
                    if (!a.Uri.StartsWith("https://" + Host + "/", StringComparison.OrdinalIgnoreCase)) { a.Cancel = true; AbrirFuera(a.Uri); }
                };
                await DarPreferencias();
                web.Navigate("https://" + Host + "/" + Uri.EscapeDataString(Html));
                RecordarCarpeta();
            }
            catch (WebView2RuntimeNotFoundException)
            {
                MessageBox.Show(this, Idioma.T("Falta Microsoft Edge WebView2 Runtime, que este programa necesita.\n\nSe instala desde https://developer.microsoft.com/microsoft-edge/webview2/", "This program needs Microsoft Edge WebView2 Runtime, which is missing.\n\nInstall it from https://developer.microsoft.com/microsoft-edge/webview2/"), "WIP Folders",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                Close();
            }
            catch (Exception ex)
            {
                MessageBox.Show(this, Idioma.T("No se pudo iniciar la ventana:\n\n", "The window could not start:\n\n") + ex.Message, "WIP Folders",
                    MessageBoxButtons.OK, MessageBoxIcon.Error);
                Close();
            }
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (controlador != null) controlador.Bounds = ClientRectangle;
        }

        protected override void WndProc(ref Message m)
        {
            if (m.Msg == Turno.Mensaje && m.WParam.ToInt64() == Turno.Huella(raiz))
            {
                if (WindowState == FormWindowState.Minimized) WindowState = FormWindowState.Normal;
                Activate();
            }
            base.WndProc(ref m);
        }

        /* «Otra carpeta…»: devuelve si cambió (el HTML se recarga). */
        bool CambiarCarpeta()
        {
            var r = SelectorCarpeta.Pedir(Handle, Idioma.T("Elige la carpeta de tus tareas", "Choose your tasks folder"), raiz);
            if (r == null) return false;
            r = Normalizar(r);
            if (r.Equals(raiz, StringComparison.OrdinalIgnoreCase)) return false;
            var nuevo = Turno.Tomar(r);
            if (nuevo == null) return false;        // ya está en otra ventana, que pasa al frente
            turno.Dispose();
            turno = nuevo;
            espera.Stop();
            nuevos.Clear();
            cambiados.Clear();
            leida = false;
            lectura = null;
            vigia?.Dispose();
            vigiaCarpetas?.Dispose();
            OlvidarAccesos();
            raiz = r;
            archivo = null;
            Vigilar();              // antes de leer, para no perder ningún cambio
            // Como al arrancar: la carpeta se lee mientras el HTML se recarga, no después.
            lectura = EmpezarLectura(r);
            RecordarCarpeta();
            return true;
        }

        protected override void OnFormClosed(FormClosedEventArgs e)
        {
            turno?.Dispose();
            parar?.Cancel();
            vigia?.Dispose();
            vigiaCarpetas?.Dispose();
            lock (vigiasEnlaces) foreach (var v in vigiasEnlaces) v.Dispose();
            controlador?.Close();
            base.OnFormClosed(e);
        }

        /* La carpeta oculta «.wip-folders» guarda el cargador nativo de WebView2 y su perfil.
           Empieza por punto: el outliner no la recorre. */
        void PrepararDatos()
        {
            var d = Directory.CreateDirectory(datos);
            if (!instalado) d.Attributes |= FileAttributes.Hidden;
            var cargador = Path.Combine(datos, "WebView2Loader.dll");
            var bytes = Programa.Recurso("wv2-loader.dll");
            if (!File.Exists(cargador) || new FileInfo(cargador).Length != bytes.Length) File.WriteAllBytes(cargador, bytes);
            if (!instalado) return;
            // La página va dentro del programa; WebView2 la lee de aquí.
            var pagina = Path.Combine(Directory.CreateDirectory(Path.Combine(datos, "pagina")).FullName, Html);
            bytes = Programa.Recurso("pagina.html");
            if (!File.Exists(pagina) || !((System.Collections.IStructuralEquatable)File.ReadAllBytes(pagina)).Equals(bytes, EqualityComparer<byte>.Default))
                File.WriteAllBytes(pagina, bytes);
        }

        static void AbrirFuera(string uri)
        {
            if (Uri.TryCreate(uri, UriKind.Absolute, out var u) && (u.Scheme == Uri.UriSchemeHttp || u.Scheme == Uri.UriSchemeHttps))
                Process.Start(new ProcessStartInfo(u.AbsoluteUri) { UseShellExecute = true });
        }

        /* ------------------------------------------------------------------
           Avisos de Windows: .wip creados, modificados, borrados o renombrados.
           Se agrupan 400 ms y se mandan al HTML en un solo mensaje.
           ------------------------------------------------------------------ */
        void Vigilar()
        {
            try { vigia = CrearVigia(raiz); }
            catch (Exception) { vigia = null; }      // hay unidades de red que no avisan: queda «Releer»
            try { vigiaCarpetas = CrearVigiaCarpetas(raiz); }
            catch (Exception) { vigiaCarpetas = null; }
        }

        /* Al volver a leer la carpeta, lo de los accesos directos se olvida. Lo que se estaba recorriendo ya lo cortó
           EmpezarLectura(), que cancela «parar». */
        void OlvidarAccesos()
        {
            accesos = Mapa();
            enlaces = Mapa();
            seguidas = new List<string> { raiz.EndsWith("\\") ? raiz : raiz + "\\" };
            recorriendo.Clear();
            lock (vigiasEnlaces) { foreach (var v in vigiasEnlaces) v.Dispose(); vigiasEnlaces.Clear(); }
        }

        /* La carpeta (o el .wip) de un acceso directo ya leído también avisa; Relativa() pasa sus rutas a las del HTML.
           Se prepara en otro hilo: preguntar por una carpeta de un servidor lento no debe congelar la ventana. */
        void VigilarEnlace(string destino)
        {
            var lista = enlaces;
            Task.Run(() =>
            {
                var nuevos = new List<FileSystemWatcher>();
                try
                {
                    if (Directory.Exists(destino))
                    {
                        nuevos.Add(CrearVigia(destino));
                        nuevos.Add(CrearVigiaCarpetas(destino));
                    }
                    else
                    {
                        var v = CrearVigia(Path.GetDirectoryName(destino), false);       // un .wip: solo ese archivo
                        v.Filter = Path.GetFileName(destino);
                        nuevos.Add(v);
                    }
                }
                catch (Exception) { }       // hay carpetas de red que no avisan: queda «Releer»
                lock (vigiasEnlaces)
                {
                    if (IsDisposed || !enlaces.ContainsValue(destino) || (lista != enlaces && !lista.ContainsValue(destino))) foreach (var v in nuevos) v.Dispose();
                    else vigiasEnlaces.AddRange(nuevos);
                }
            });
        }

        FileSystemWatcher CrearVigia(string carpeta, bool subcarpetas = true)
        {
            var vigia = new FileSystemWatcher(carpeta)
            {
                IncludeSubdirectories = subcarpetas,
                NotifyFilter = NotifyFilters.FileName | NotifyFilters.LastWrite | NotifyFilters.Size,
                InternalBufferSize = 64 * 1024
            };
            vigia.Changed += (s, e) => { if (!EsMarcado(e.FullPath)) Anotar(e.FullPath, EsLogo(e.FullPath)); };
            vigia.Created += (s, e) => Anotar(e.FullPath, true);
            vigia.Deleted += (s, e) => Anotar(e.FullPath, EsMarcado(e.FullPath) || EsLogo(e.FullPath));
            vigia.Renamed += (s, e) => { Anotar(e.OldFullPath, EsMarcado(e.OldFullPath) || EsLogo(e.OldFullPath)); Anotar(e.FullPath, true); };
            vigia.Error += (s, e) => BeginInvoke((Action)(() => { nuevos.Add("*"); espera.Stop(); espera.Start(); }));
            vigia.EnableRaisingEvents = true;
            return vigia;
        }

        /* Al mover, renombrar o borrar una carpeta, Windows no avisa de los archivos que lleva dentro. Va en un vigía aparte
           porque así todo lo que avisa es una carpeta: de una borrada ya no se puede preguntar qué era. */
        FileSystemWatcher CrearVigiaCarpetas(string carpeta)
        {
            var vigiaCarpetas = new FileSystemWatcher(carpeta)
            {
                IncludeSubdirectories = true,
                NotifyFilter = NotifyFilters.DirectoryName,
                InternalBufferSize = 64 * 1024
            };
            vigiaCarpetas.Created += (s, e) => AnotarCarpeta(e.FullPath);
            vigiaCarpetas.Deleted += (s, e) => AnotarCarpeta(e.FullPath);
            vigiaCarpetas.Renamed += (s, e) => { AnotarCarpeta(e.OldFullPath); AnotarCarpeta(e.FullPath); };
            vigiaCarpetas.Error += (s, e) => { if (IsHandleCreated) BeginInvoke((Action)Reescanear); };
            vigiaCarpetas.EnableRaisingEvents = true;
            return vigiaCarpetas;
        }

        void AnotarCarpeta(string ruta)
        {
            var rel = Relativa(ruta);
            if (rel == null || !IsHandleCreated) return;
            foreach (var nombre in rel.Split('/')) if (Lectura.SeOmite(nombre)) return;
            BeginInvoke((Action)Reescanear);
        }

        void Reescanear()
        {
            nuevos.Add("*");
            espera.Stop();
            espera.Start();
        }

        /* Archivos de otro tipo con «(wip)» en el nombre: el HTML solo los lista, así que importa si aparecen o desaparecen
           (se anotan como nuevos, para que vuelva a escanear), no si cambia su contenido. */
        // «(wip)», con etiquetas «(wip scc revisar)», con vencimiento «(wip dd 2026-12-31)» / «(wip dd-2026-12-31)» / «(wip dd:2026-12-31)»,
        // o con ambas. El HTML usa la misma expresión; aquí sin grupos de captura, porque QuitarMarca numera los suyos.
        static readonly Regex Marca = new Regex(@"\(wip(?:\s+(?!dd\b)[^\s()]+)*(?:\s+dd[:\s\-]\s*\d{4}-\d{2}-\d{2})?\s*\)", RegexOptions.IgnoreCase);

        internal static bool EsMarcado(string ruta)
        {
            var nombre = ruta.Substring(ruta.LastIndexOf('\\') + 1);
            return Marca.IsMatch(nombre) && !nombre.StartsWith("~$")
                && !nombre.EndsWith(".wip", StringComparison.OrdinalIgnoreCase);
        }

        /* Un «.svg.wip» es un logo: el HTML lo muestra. Cualquier cambio suyo se anota como nuevo, para que se vuelva a leer. */
        internal static bool EsLogo(string ruta) => ruta.EndsWith(".svg.wip", StringComparison.OrdinalIgnoreCase);

        void Anotar(string ruta, bool nuevo)
        {
            if (!ruta.EndsWith(".wip", StringComparison.OrdinalIgnoreCase) && !EsMarcado(ruta)) return;
            if (ruta.StartsWith(datos + "\\", StringComparison.OrdinalIgnoreCase)) return;
            var rel = Relativa(ruta);
            if (rel == null || !IsHandleCreated) return;
            BeginInvoke((Action)(() =>
            {
                (nuevo ? nuevos : cambiados).Add(rel);
                espera.Stop();
                espera.Start();
            }));
        }

        void EnviarCambios()
        {
            espera.Stop();
            if (web == null || !leida || (nuevos.Count == 0 && cambiados.Count == 0)) return;
            Enviar(new Dictionary<string, object>
            {
                ["evento"] = "cambios",
                ["nuevos"] = new List<string>(nuevos),
                ["cambiados"] = new List<string>(cambiados)
            });
            nuevos.Clear();
            cambiados.Clear();
        }

        /* ------------------------------------------------------------------
           Puente con el HTML: { id, op, ... } → { id, ok, datos | error }.
           ------------------------------------------------------------------ */
        void AlRecibirMensaje(object sender, CoreWebView2WebMessageReceivedEventArgs e)
        {
            if (!e.Source.StartsWith("https://" + Host + "/", StringComparison.OrdinalIgnoreCase)) return;
            Dictionary<string, object> m;
            try { m = json.Deserialize<Dictionary<string, object>>(e.TryGetWebMessageAsString()); }
            catch { return; }
            // El cuadro de archivos es modal: no se abre dentro del aviso de WebView2, sino al terminar de atenderlo.
            if (Texto(m, "op") == "elegir" || Texto(m, "op") == "cambiarCarpeta") BeginInvoke((Action)(() => Responder(m)));
            else if (Texto(m, "op") == "arbol") ResponderArbol(m);
            else if (Texto(m, "op") == "leerAcceso") ResponderAcceso(m);
            else if ((Texto(m, "op") ?? "").StartsWith("google.")) BeginInvoke((Action)(() => ResponderGoogle(m)));
            else Responder(m);
        }

        /* Lee la carpeta (o el .wip) de un acceso directo. Responde { carpeta: {…como «arbol»} }, { archivo: […] },
           { repetido: true } si lleva a algo ya leído, { noExiste: true } si su destino no existe, o { ignorado: true } si se ignoró (o se volvió a leer todo) mientras tanto. */
        async void ResponderAcceso(Dictionary<string, object> m)
        {
            var id = m.TryGetValue("id", out var v) ? v : null;
            var rel = (Texto(m, "ruta") ?? "").Replace('/', '\\').Trim('\\');
            var gen = parar;
            if (gen == null || !accesos.TryGetValue(rel, out var destino))
            {
                ResponderError(id, new ErrorArchivo("NotFoundError", Idioma.T("No es un acceso directo de esta carpeta.", "It is not a shortcut of this folder.")));
                return;
            }
            CortarAcceso(rel);              // si ya se estaba recorriendo, empieza de nuevo
            if (Lectura.Choca(destino, seguidas)) { Enviar(new Dictionary<string, object> { ["id"] = id, ["ok"] = true, ["datos"] = new Dictionary<string, object> { ["repetido"] = true } }); return; }
            var marca = destino.EndsWith("\\") ? destino : destino + "\\";
            seguidas.Add(marca);
            var cts = System.Threading.CancellationTokenSource.CreateLinkedTokenSource(gen.Token);
            recorriendo[rel] = cts;
            var fuera = new List<string>(seguidas);
            fuera.Remove(marca);
            var nombre = rel.Substring(rel.LastIndexOf('\\') + 1);
            var t = Task.Run<object>(() =>
            {
                // Si el destino ya no existe, el acceso directo no se muestra: «noExiste» (null aquí).
                if (destino.EndsWith(".wip", StringComparison.OrdinalIgnoreCase))
                    return File.Exists(destino) ? Lectura.LeerUnWip(destino, nombre) : null;
                return Directory.Exists(destino) ? Lectura.Leer(destino, cts.Token, fuera) : null;
            });
            await Task.WhenAny(t, Task.Delay(System.Threading.Timeout.Infinite, cts.Token));
            if (recorriendo.TryGetValue(rel, out var este) && este == cts) recorriendo.Remove(rel);
            if (IsDisposed || web == null) return;
            if (cts.IsCancellationRequested || gen != parar)         // CortarAcceso() ya quitó su marca
            {
                Enviar(new Dictionary<string, object> { ["id"] = id, ["ok"] = true, ["datos"] = new Dictionary<string, object> { ["ignorado"] = true } });
                return;
            }
            object r;
            try { r = t.Result; }
            catch (AggregateException ex)
            {
                if (gen == parar) seguidas.Remove(marca);
                ResponderError(id, ex.InnerException);
                return;
            }
            if (r == null)
            {
                seguidas.Remove(marca);
                Enviar(new Dictionary<string, object> { ["id"] = id, ["ok"] = true, ["datos"] = new Dictionary<string, object> { ["noExiste"] = true } });
                return;
            }
            enlaces = new Dictionary<string, string>(enlaces, StringComparer.OrdinalIgnoreCase) { [rel] = destino };
            VigilarEnlace(destino);
            if (r is Lectura.Resultado res)
            {
                foreach (var x in res.Accesos) accesos[rel + "\\" + x.Key] = x.Value;
                web.PostWebMessageAsJson("{\"id\":" + json.Serialize(id) + ",\"ok\":true,\"datos\":{\"carpeta\":" + res.Json + "}}");
            }
            else Enviar(new Dictionary<string, object> { ["id"] = id, ["ok"] = true, ["datos"] = new Dictionary<string, object> { ["archivo"] = r } });
        }

        /* Corta la lectura de un acceso directo en curso y quita su marca de «seguidas», para que se pueda volver a recorrer. */
        void CortarAcceso(string rel)
        {
            if (!recorriendo.TryGetValue(rel, out var cts)) return;
            cts.Cancel();
            recorriendo.Remove(rel);
            if (accesos.TryGetValue(rel, out var destino)) seguidas.Remove(destino.EndsWith("\\") ? destino : destino + "\\");
        }

        /* Una lectura nueva de toda la carpeta, sin seguir los accesos directos. */
        Task<Lectura.Resultado> EmpezarLectura(string carpeta)
        {
            parar?.Cancel();
            parar = new System.Threading.CancellationTokenSource();
            var tope = parar.Token;
            return Task.Run(() => Lectura.Leer(carpeta, tope, new string[0]));
        }

        /* Toda la carpeta de una vez. Se lee en otro hilo y el resultado ya viene en JSON. */
        async void ResponderArbol(Dictionary<string, object> m)
        {
            var carpeta = raiz;
            var t = lectura ?? EmpezarLectura(carpeta);
            lectura = null;
            Lectura.Resultado arbol;
            try { arbol = await t; }
            catch (Exception ex) { ResponderError(m["id"], ex); return; }
            if (carpeta != raiz || web == null || IsDisposed) return;       // mientras tanto se eligió otra carpeta o se cerró
            OlvidarAccesos();
            foreach (var x in arbol.Accesos) accesos[x.Key] = x.Value;
            web.PostWebMessageAsJson("{\"id\":" + json.Serialize(m["id"]) + ",\"ok\":true,\"datos\":" + arbol.Json + "}");
            leida = true;
            if (nuevos.Count + cambiados.Count > 0) espera.Start();
        }

        /* Google Calendar: lo mismo que Responder, pero sin detener la ventana mientras contesta. */
        async void ResponderGoogle(Dictionary<string, object> m)
        {
            var id = m.TryGetValue("id", out var v) ? v : null;
            try
            {
                var r = await AtenderGoogle(Texto(m, "op"), m);
                if (!IsDisposed) Enviar(new Dictionary<string, object> { ["id"] = id, ["ok"] = true, ["datos"] = r });
            }
            catch (Exception ex) { if (!IsDisposed) ResponderError(id, ex); }
        }

        async Task<object> AtenderGoogle(string op, Dictionary<string, object> m)
        {
            switch (op)
            {
                case "google.estado":
                    return google.Estado(raiz);

                case "google.conectar":
                {
                    var carpeta = raiz;
                    string credencial = null;
                    if (Texto(m, "otra") == "si" || !(bool)((Dictionary<string, object>)google.Estado(raiz))["configurado"])
                        using (var d = new OpenFileDialog())
                        {
                            d.Title = Idioma.T("La credencial que descargaste de Google Cloud", "The credential you downloaded from Google Cloud");
                            d.Filter = Idioma.T("Credencial de Google (*.json)|*.json", "Google credential (*.json)|*.json");
                            d.RestoreDirectory = true;
                            if (d.ShowDialog(this) != DialogResult.OK) return null;
                            credencial = d.FileName;
                        }
                    Respaldar(m);
                    await google.Conectar(credencial, carpeta);
                    if (!IsDisposed) Activate();
                    return google.Estado(raiz);
                }

                case "google.carpeta":
                    Respaldar(m);
                    google.UsarCarpeta(raiz);
                    return google.Estado(raiz);

                case "google.respaldar":
                    Respaldar(m, "google-");
                    return null;

                case "google.desconectar":
                    await google.Desconectar();
                    return google.Estado(raiz);

                case "google.sincronizar":
                {
                    var tareas = new List<Google.Tarea>();
                    foreach (Dictionary<string, object> t in (System.Collections.IEnumerable)m["tareas"])
                        tareas.Add(new Google.Tarea { Id = Texto(t, "id"), Titulo = Texto(t, "titulo"), Detalle = Texto(t, "detalle"), Fecha = Texto(t, "fecha"), Hora = Texto(t, "hora") });
                    return await google.Sincronizar(raiz, tareas, Texto(m, "zona"), Texto(m, "parcial") == "si");
                }

                default:
                    throw new ErrorArchivo("NotSupportedError", Idioma.T("Operación desconocida: ", "Unknown operation: ") + op);
            }
        }

        /* Una copia de los .wip antes de empezar a ponerles «id:», y de los que van a cambiar por Google («google-…»: quedan las 50 últimas). */
        void Respaldar(Dictionary<string, object> m, string prefijo = "")
        {
            var respaldos = Path.Combine(DatosUsuario, "respaldos");
            var destino = Path.Combine(respaldos, prefijo + DateTime.Now.ToString("yyyyMMdd-HHmmss"));
            if (prefijo.Length > 0 && Directory.Exists(respaldos))
            {
                var viejos = Directory.GetDirectories(respaldos, prefijo + "????????-??????");
                Array.Sort(viejos, StringComparer.Ordinal);
                for (var i = 0; i < viejos.Length - 49; i++) try { Directory.Delete(viejos[i], true); } catch (IOException) { }
            }
            foreach (var x in (System.Collections.IEnumerable)m["rutas"])
            {
                var r = ResolverWip(x as string);
                var copia = Path.Combine(destino, (x as string).Replace('/', '\\').Trim('\\'));
                Directory.CreateDirectory(Path.GetDirectoryName(copia));
                File.Copy(r, copia, true);
            }
        }

        /* Las preferencias llegan al HTML antes de que se cargue (también al recargarlo). WebView2 tarda un momento en
           aceptarlas: las entregas van en fila, y «recargar» espera a la última. */
        Task entrega = Task.CompletedTask;
        Task DarPreferencias() => entrega = Entregar(entrega);

        async Task Entregar(Task anterior)
        {
            try { await anterior; } catch { }       // su error ya lo vio quien la pidió
            var antes = guionPreferencias;
            guionPreferencias = await web.AddScriptToExecuteOnDocumentCreatedAsync("window.wipPreferencias = " + preferencias.Json + ";");
            if (antes != null) web.RemoveScriptToExecuteOnDocumentCreated(antes);
        }

        async void Recargar()
        {
            try { await entrega; } catch { }        // se recarga igual, con las preferencias que haya
            if (!IsDisposed) web?.Reload();
        }

        void Responder(Dictionary<string, object> m)
        {
            var id = m.TryGetValue("id", out var v) ? v : null;
            try
            {
                var datosRespuesta = Atender(Texto(m, "op"), m);
                Enviar(new Dictionary<string, object> { ["id"] = id, ["ok"] = true, ["datos"] = datosRespuesta });
            }
            catch (Exception ex) { ResponderError(id, ex); }
        }

        void ResponderError(object id, Exception ex)
        {
            var nombre = ex is ErrorArchivo ea ? ea.Nombre
                : ex is FileNotFoundException || ex is DirectoryNotFoundException ? "NotFoundError"
                : ex is UnauthorizedAccessException ? "NotAllowedError"
                : "Error";
            Enviar(new Dictionary<string, object>
            {
                ["id"] = id, ["ok"] = false,
                ["error"] = new Dictionary<string, object> { ["nombre"] = nombre, ["mensaje"] = ex.Message }
            });
        }

        void Enviar(object mensaje) => web?.PostWebMessageAsJson(json.Serialize(mensaje));

        object Atender(string op, Dictionary<string, object> m)
        {
            switch (op)
            {
                case "inicio":
                {
                    var nombre = Path.GetFileName(raiz);
                    var rel = archivo == null ? null : Relativa(archivo);
                    archivo = null;
                    return new Dictionary<string, object>
                    {
                        ["raiz"] = raiz, ["nombre"] = nombre.Length > 0 ? nombre : raiz, ["instalado"] = instalado, ["archivo"] = rel,
                        ["usuario"] = Environment.UserName
                    };
                }

                case "preferencia":
                    preferencias.Poner(Texto(m, "clave"), Texto(m, "valor"));
                    if (Texto(m, "clave") == Idioma.Clave) Idioma.Cambio();
                    _ = DarPreferencias();
                    return null;

                case "recargar":
                    Recargar();
                    return null;

                case "cambiarCarpeta":
                    return CambiarCarpeta();

                case "ignorarAcceso":           // «Ignorar» en un acceso directo que se está recorriendo
                {
                    CortarAcceso((Texto(m, "ruta") ?? "").Replace('/', '\\').Trim('\\'));
                    return null;
                }

                case "existe":
                {
                    var r = Resolver(Texto(m, "ruta"));
                    if (Directory.Exists(r)) throw new ErrorArchivo("TypeMismatchError", Idioma.T("Es una carpeta.", "It is a folder."));
                    if (!File.Exists(r)) throw new ErrorArchivo("NotFoundError", Idioma.T("No existe el archivo.", "The file does not exist."));
                    return null;
                }

                case "crear":
                {
                    var r = ResolverWip(Texto(m, "ruta"));
                    if (EsLogo(r)) throw new ErrorArchivo("SecurityError", Idioma.T("Los logos no se modifican.", "Logos are not modified."));
                    if (Directory.Exists(r)) throw new ErrorArchivo("TypeMismatchError", Idioma.T("Ya hay una carpeta con ese nombre.", "There is already a folder with that name."));
                    if (!File.Exists(r)) using (new FileStream(r, FileMode.CreateNew)) { }
                    return null;
                }

                case "leer":
                {
                    var r = ResolverWip(Texto(m, "ruta"));
                    if (!File.Exists(r)) throw new ErrorArchivo("NotFoundError", Idioma.T("No existe el archivo.", "The file does not exist."));
                    byte[] bytes;
                    using (var s = new FileStream(r, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                    using (var ms = new MemoryStream()) { s.CopyTo(ms); bytes = ms.ToArray(); }
                    return new Dictionary<string, object> { ["base64"] = Convert.ToBase64String(bytes), ["modificado"] = Modificado(r) };
                }

                case "escribir":
                {
                    var r = ResolverWip(Texto(m, "ruta"));
                    if (EsLogo(r)) throw new ErrorArchivo("SecurityError", Idioma.T("Los logos no se modifican.", "Logos are not modified."));
                    if (!File.Exists(r)) throw new ErrorArchivo("NotFoundError", Idioma.T("No existe el archivo.", "The file does not exist."));
                    // Se escribe en un temporal y se reemplaza: si algo falla, el .wip queda como estaba.
                    var tmp = r + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp";
                    File.WriteAllText(tmp, Texto(m, "texto") ?? "", new UTF8Encoding(false));
                    try { File.Replace(tmp, r, null, true); }
                    catch (IOException) { File.Copy(tmp, r, true); File.Delete(tmp); }
                    return new Dictionary<string, object> { ["modificado"] = Modificado(r) };
                }

                case "explorador":
                {
                    var r = Resolver(Texto(m, "ruta"));
                    if (File.Exists(r)) Process.Start("explorer.exe", "/select,\"" + r + "\"");
                    else if (Directory.Exists(r)) Process.Start("explorer.exe", "\"" + r + "\"");
                    else throw new ErrorArchivo("NotFoundError", Idioma.T("No existe.", "It does not exist."));
                    return null;
                }

                case "editor":
                {
                    var r = ResolverWip(Texto(m, "ruta"));
                    if (!File.Exists(r)) throw new ErrorArchivo("NotFoundError", Idioma.T("No existe el archivo.", "The file does not exist."));
                    Editor.Abrir(r);
                    return null;
                }

                case "elegir":
                    return Texto(m, "carpeta") == "si" ? ElegirCarpeta(ResolverWip(Texto(m, "ruta"))) : ElegirArchivo(ResolverWip(Texto(m, "ruta")));

                case "agregarLogo":            // «Agregar ícono…» en el menú de una carpeta
                    return AgregarLogo(Resolver(Texto(m, "carpeta")));

                case "abrir":
                    return AbrirEnlace(Resolver(Texto(m, "ruta")), Texto(m, "destino"), Texto(m, "mostrar") == "si");

                case "quitarMarca":
                    return QuitarMarca(Resolver(Texto(m, "ruta")));

                case "renombrarMarca":          // «Editar etiquetas…» de un archivo marcado: cambia lo que va en «(wip …)»
                    return RenombrarMarca(Resolver(Texto(m, "ruta")), Texto(m, "nombre"));

                default:
                    throw new ErrorArchivo("NotSupportedError", Idioma.T("Operación desconocida: ", "Unknown operation: ") + op);
            }
        }

        /* Pide un archivo (de cualquier tipo), empezando en la carpeta del .wip. Devuelve su nombre y su destino
           (relativo a esa carpeta si está dentro de la raíz; si no, la ruta completa), o null si se cancela. */
        object ElegirArchivo(string wip)
        {
            var carpeta = Path.GetDirectoryName(wip);
            using (var d = new OpenFileDialog())
            {
                d.Title = Idioma.T("Link a archivo", "Link to file");
                d.InitialDirectory = carpeta;
                d.Filter = Idioma.T("Todos los archivos (*.*)|*.*", "All files (*.*)|*.*");
                d.CheckFileExists = true;
                d.RestoreDirectory = true;
                if (d.ShowDialog(this) != DialogResult.OK) return null;
                var r = Path.GetFullPath(d.FileName);
                return new Dictionary<string, object> { ["nombre"] = Path.GetFileName(r), ["destino"] = Destino(carpeta, r) };
            }
        }

        /* «Agregar ícono…»: pide un .svg y lo copia en la carpeta como «nombre.svg.wip» (si ya hay uno, «nombre (2).svg.wip»).
           Es la única forma en que el programa escribe un logo: se copia tal cual, y la página lo dibuja como imagen.
           Devuelve { nombre, base64 } para mostrarlo enseguida, o null si se cancela. */
        object AgregarLogo(string carpeta)
        {
            if (!Directory.Exists(carpeta)) throw new ErrorArchivo("NotFoundError", Idioma.T("No existe la carpeta.", "The folder does not exist."));
            string origen;
            using (var d = new OpenFileDialog())
            {
                d.Title = Idioma.T("Agregar ícono a la carpeta", "Add icon to folder");
                d.InitialDirectory = carpeta;
                d.Filter = Idioma.T("Imágenes SVG (*.svg)|*.svg", "SVG images (*.svg)|*.svg");
                d.CheckFileExists = true;
                d.RestoreDirectory = true;
                if (d.ShowDialog(this) != DialogResult.OK) return null;
                origen = d.FileName;
            }
            var bytes = File.ReadAllBytes(origen);
            if (bytes.Length > 2 * 1024 * 1024) throw new ErrorArchivo("Error", string.Format(Idioma.T("«{0}» pesa más de 2 MB.", "“{0}” is larger than 2 MB."), Path.GetFileName(origen)));
            if (Encoding.UTF8.GetString(bytes).IndexOf("<svg", StringComparison.OrdinalIgnoreCase) < 0)
                throw new ErrorArchivo("Error", string.Format(Idioma.T("«{0}» no es un SVG.", "“{0}” is not an SVG."), Path.GetFileName(origen)));
            var nombreBase = Path.GetFileNameWithoutExtension(origen);
            var nombre = nombreBase + ".svg.wip";
            for (int n = 2; File.Exists(Path.Combine(carpeta, nombre)) || Directory.Exists(Path.Combine(carpeta, nombre)); n++)
                nombre = nombreBase + " (" + n + ").svg.wip";
            using (var f = new FileStream(Path.Combine(carpeta, nombre), FileMode.CreateNew)) f.Write(bytes, 0, bytes.Length);
            return new Dictionary<string, object> { ["nombre"] = nombre, ["base64"] = Convert.ToBase64String(bytes) };
        }

        /* Lo mismo con una carpeta. */
        object ElegirCarpeta(string wip)
        {
            var carpeta = Path.GetDirectoryName(wip);
            var r = SelectorCarpeta.Pedir(Handle, Idioma.T("Link a carpeta", "Link to folder"), carpeta);
            if (r == null) return null;
            r = Path.GetFullPath(r);
            if (r.Length > 3) r = r.TrimEnd('\\');
            var nombre = Path.GetFileName(r);
            return new Dictionary<string, object> { ["nombre"] = nombre.Length > 0 ? nombre : r, ["destino"] = Destino(carpeta, r) };
        }

        string Destino(string carpeta, string archivo)
        {
            if (!archivo.StartsWith(Prefijo, StringComparison.OrdinalIgnoreCase)) return archivo;
            var de = carpeta.TrimEnd('\\').Split('\\');
            var a = archivo.Split('\\');
            var n = 0;
            while (n < de.Length && n < a.Length - 1 && de[n].Equals(a[n], StringComparison.OrdinalIgnoreCase)) n++;
            var partes = new List<string>();
            for (var i = n; i < de.Length; i++) partes.Add("..");
            for (var i = n; i < a.Length; i++) partes.Add(a[i]);
            return string.Join("/", partes);
        }

        /* ------------------------------------------------------------------
           Enlaces a archivos y carpetas escritos en una tarea. A diferencia de los .wip, pueden estar
           fuera de la raíz: los abre su programa, y lo que se ejecuta solo se muestra en su carpeta.
           ------------------------------------------------------------------ */
        static readonly HashSet<string> Ejecutables = new HashSet<string>((
            ".exe .com .bat .cmd .ps1 .psm1 .psd1 .ps1xml .psc1 .vbs .vbe .vb .js .jse .ws .wsf .wsh .wsc .sct .msi .msp .mst .msc .msix " +
            ".msixbundle .appx .appxbundle .appinstaller .hta .scr .pif .cpl .reg .lnk .url .website .jar .jnlp .application .appref-ms " +
            ".gadget .inf .scf .settingcontent-ms .library-ms .search-ms .searchconnector-ms .chm .hlp .py .pyw .pyz .pyzw .rb .pl .sh " +
            ".xll .xlam .wll .ppam .diagcab .diagcfg .msu .theme .themepack .rdp .iqy .slk .iso .img .vhd .vhdx .dll .ocx .ahk").Split(' '),
            StringComparer.OrdinalIgnoreCase);

        static bool EsEjecutable(string ruta)
        {
            var ext = Path.GetExtension(ruta);
            if (ext.Length == 0) return false;
            return Ejecutables.Contains(ext)
                || (";" + Environment.GetEnvironmentVariable("PATHEXT") + ";").IndexOf(";" + ext + ";", StringComparison.OrdinalIgnoreCase) >= 0;
        }

        static string RutaEnlace(string wip, string destino)
        {
            destino = (destino ?? "").Trim();
            if (destino.StartsWith("file:", StringComparison.OrdinalIgnoreCase))
            {
                if (!Uri.TryCreate(destino, UriKind.Absolute, out var u) || !u.IsFile) throw new ErrorArchivo("SyntaxError", Idioma.T("La dirección no es válida.", "The address is not valid."));
                destino = u.LocalPath;
            }
            destino = destino.Replace('/', '\\');
            var dos = destino.LastIndexOf(':');
            // «C:\…» sí; otros protocolos (mailto:, ms-…:), flujos de datos y «C:x» (relativa a la unidad), no.
            var conUnidad = dos == 1 && char.IsLetter(destino[0]) && destino.Length > 2 && destino[2] == '\\';
            if (destino.Length == 0 || (dos >= 0 && !conUnidad) || destino.StartsWith(@"\\?\") || destino.StartsWith(@"\\.\"))
                throw new ErrorArchivo("SecurityError", Idioma.T("La ruta no es válida.", "The path is not valid."));
            string completa;
            try { completa = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(wip), destino)); }
            catch (ArgumentException) { throw new ErrorArchivo("SyntaxError", Idioma.T("La ruta no es válida.", "The path is not valid.")); }
            return completa.Length > 3 ? completa.TrimEnd('\\') : completa;
        }

        static object AbrirEnlace(string wip, string destino, bool mostrar)
        {
            var r = RutaEnlace(wip, destino);
            if (!File.Exists(r) && !Directory.Exists(r) && destino.IndexOf('%') >= 0)      // «Mis%20datos»
                r = RutaEnlace(wip, Uri.UnescapeDataString(destino));
            if (Directory.Exists(r))
            {
                Process.Start("explorer.exe", "\"" + r + "\"");
                return "carpeta";
            }
            if (!File.Exists(r)) throw new ErrorArchivo("NotFoundError", string.Format(Idioma.T("no existe «{0}».", "“{0}” does not exist."), r));
            var bloqueado = EsEjecutable(r);
            if (!mostrar && !bloqueado)
            {
                try
                {
                    Process.Start(new ProcessStartInfo(r) { UseShellExecute = true, WorkingDirectory = Path.GetDirectoryName(r) });
                    return "abierto";
                }
                catch (Win32Exception ex) when (ex.NativeErrorCode == 1223) { return "cancelado"; }
                catch (Win32Exception ex) when (ex.NativeErrorCode == 1155) { }     // sin programa asociado: se muestra en su carpeta
            }
            Process.Start("explorer.exe", "/select,\"" + r + "\"");
            return bloqueado && !mostrar ? "bloqueado" : "mostrado";
        }

        /* «Informe (wip).docx» → «Informe.docx». Devuelve el nombre nuevo, que nunca pisa otro archivo. */
        static string QuitarMarca(string ruta)
        {
            if (!EsMarcado(ruta)) throw new ErrorArchivo("SecurityError", Idioma.T("El nombre no lleva «(wip)».", "The name has no “(wip)”."));
            if (!File.Exists(ruta)) throw new ErrorArchivo("NotFoundError", Idioma.T("el archivo ya no existe.", "the file no longer exists."));
            // Se va también el separador de delante («Informe (wip)», «Informe_(wip)»), salvo que haga falta: «A (wip)B» → «A B».
            var nombre = Regex.Replace(Path.GetFileName(ruta), @"([ _\-]*)" + Marca + @"([\p{L}\p{N}]?)",
                x => x.Groups[2].Length > 0 ? x.Groups[1].Value + x.Groups[2].Value : "", RegexOptions.IgnoreCase).Trim();
            if (Path.GetFileNameWithoutExtension(nombre).Trim().Length == 0) throw new ErrorArchivo("Error", Idioma.T("el archivo se quedaría sin nombre.", "the file would be left without a name."));
            // Si ya existe, se numera como en el Explorador: «Informe (2).docx», «Informe (3).docx»…
            var carpeta = Path.GetDirectoryName(ruta);
            var sinExtension = Path.GetFileNameWithoutExtension(nombre);
            var extension = Path.GetExtension(nombre);
            for (var n = 2; File.Exists(Path.Combine(carpeta, nombre)) || Directory.Exists(Path.Combine(carpeta, nombre)); n++)
                nombre = sinExtension + " (" + n + ")" + extension;
            var nueva = Path.Combine(carpeta, nombre);
            try { File.Move(ruta, nueva); }
            catch (IOException ex) when ((ex.HResult & 0xFFFF) == 32) { throw new ErrorArchivo("Error", Idioma.T("está abierto en otro programa. Ciérralo y repite.", "it is open in another program. Close it and try again.")); }
            return nombre;
        }

        /* «Informe (wip scc).docx» → «Informe (wip scc revisar).docx», en la misma carpeta. El nombre nuevo debe seguir
           marcado y no pisar otro archivo. Devuelve el nombre nuevo. */
        static string RenombrarMarca(string ruta, string nombre)
        {
            if (!EsMarcado(ruta)) throw new ErrorArchivo("SecurityError", Idioma.T("El nombre no lleva «(wip)».", "The name has no “(wip)”."));
            if (!File.Exists(ruta)) throw new ErrorArchivo("NotFoundError", Idioma.T("el archivo ya no existe.", "the file no longer exists."));
            nombre = (nombre ?? "").Trim();
            if (nombre.Length == 0 || nombre.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 || !EsMarcado(nombre))
                throw new ErrorArchivo("Error", string.Format(Idioma.T("«{0}» no es un nombre válido.", "“{0}” is not a valid name."), nombre));
            var nueva = Path.Combine(Path.GetDirectoryName(ruta), nombre);
            if (string.Equals(nueva, ruta, StringComparison.Ordinal)) return nombre;
            if (!string.Equals(nueva, ruta, StringComparison.OrdinalIgnoreCase) && (File.Exists(nueva) || Directory.Exists(nueva)))
                throw new ErrorArchivo("Error", string.Format(Idioma.T("ya hay un archivo llamado «{0}».", "there is already a file named “{0}”."), nombre));
            try { File.Move(ruta, nueva); }
            catch (IOException ex) when ((ex.HResult & 0xFFFF) == 32) { throw new ErrorArchivo("Error", Idioma.T("está abierto en otro programa. Ciérralo y repite.", "it is open in another program. Close it and try again.")); }
            return nombre;
        }

        static string Texto(Dictionary<string, object> m, string clave) => m.TryGetValue(clave, out var v) ? v as string : null;

        internal static double Modificado(string ruta) =>
            Math.Floor((File.GetLastWriteTimeUtc(ruta) - new DateTime(1970, 1, 1, 0, 0, 0, DateTimeKind.Utc)).TotalMilliseconds);

        /* Ruta relativa del HTML («a/b.wip») → ruta completa, que debe quedar dentro de la raíz o, si pasa por un acceso
           directo, dentro de la carpeta a la que lleva (o ser el .wip al que lleva). */
        string Resolver(string rel)
        {
            rel = (rel ?? "").Replace('/', '\\').Trim('\\');
            if (rel.IndexOf(':') >= 0 || Path.IsPathRooted(rel)) throw new ErrorArchivo("SecurityError", Idioma.T("Ruta no permitida.", "Path not allowed."));
            string clave = null;
            foreach (var k in enlaces.Keys)
                if ((rel.Equals(k, StringComparison.OrdinalIgnoreCase) || rel.StartsWith(k + "\\", StringComparison.OrdinalIgnoreCase))
                    && (clave == null || k.Length > clave.Length)) clave = k;
            if (clave != null)
            {
                var destino = enlaces[clave];
                var resto = rel.Substring(clave.Length).Trim('\\');
                var r = Normalizar(resto.Length == 0 ? destino : Path.Combine(destino, resto));
                if (r.Equals(destino, StringComparison.OrdinalIgnoreCase)
                    || (Directory.Exists(destino) && r.StartsWith(destino.TrimEnd('\\') + "\\", StringComparison.OrdinalIgnoreCase)))
                    return r;
                throw new ErrorArchivo("SecurityError", Idioma.T("Ruta fuera del acceso directo.", "Path outside the shortcut."));
            }
            var completa = Normalizar(Path.Combine(raiz, rel));
            var dentro = completa.Equals(raiz, StringComparison.OrdinalIgnoreCase)
                || completa.StartsWith(Prefijo, StringComparison.OrdinalIgnoreCase);
            if (!dentro || completa.StartsWith(datos, StringComparison.OrdinalIgnoreCase))
                throw new ErrorArchivo("SecurityError", Idioma.T("Ruta fuera de la carpeta del programa.", "Path outside the program folder."));
            return completa;
        }

        /* Solo se leen y escriben archivos .wip. */
        string ResolverWip(string rel)
        {
            var r = Resolver(rel);
            if (!r.EndsWith(".wip", StringComparison.OrdinalIgnoreCase)) throw new ErrorArchivo("SecurityError", "Solo se permiten archivos .wip.");
            return r;
        }

        /* Ruta completa → la relativa del HTML, también dentro de un acceso directo (o null si no está a la vista). */
        string Relativa(string completa)
        {
            completa = Path.GetFullPath(completa);
            if (completa.StartsWith(Prefijo, StringComparison.OrdinalIgnoreCase)) return completa.Substring(Prefijo.Length).Replace('\\', '/');
            foreach (var e in enlaces)
            {
                var d = e.Value.TrimEnd('\\');
                if (completa.Equals(d, StringComparison.OrdinalIgnoreCase)) return e.Key.Replace('\\', '/');
                if (completa.StartsWith(d + "\\", StringComparison.OrdinalIgnoreCase))
                    return (e.Key + completa.Substring(d.Length)).Replace('\\', '/');
            }
            return null;
        }
    }
}
