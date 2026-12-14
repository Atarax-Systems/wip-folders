using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace WipFolders
{
    /* Lee de una vez, en varios hilos, todas las carpetas y todos los .wip de una carpeta. El resultado es el JSON que espera
       montarArbol() en el HTML: { carpetas: [[nombre, madre, error]], archivos: [[carpeta, nombre, texto, bom, modificado, error]],
       marcados: [[carpeta, nombre]], logos: [[carpeta, nombre, base64, error]], accesos: [[carpeta, nombre, destino]] },
       donde madre y carpeta son posiciones en «carpetas» (la 0 es la carpeta leída).
       Los accesos directos (.lnk) no se siguen aquí: su destino puede estar en un servidor que tarda. Se anotan en «accesos»
       (con el nombre que tendrán en el árbol) y el programa lee cada uno aparte, cuando el HTML lo pide. */
    static class Lectura
    {
        // La misma lista que CARPETAS_IGNORADAS en el HTML; también se omiten las que empiezan por «.» o «$».
        static readonly HashSet<string> Ignoradas = new HashSet<string>(StringComparer.Ordinal)
            { "node_modules", "__pycache__", "venv", "bower_components", "System Volume Information", "$RECYCLE.BIN" };
        internal static bool SeOmite(string nombre) => nombre.Length == 0 || nombre[0] == '.' || nombre[0] == '$' || Ignoradas.Contains(nombre);
        const int ProfMax = 40;
        const long LogoMax = 2 * 1024 * 1024;

        sealed class Carpeta
        {
            public string Nombre, Error;
            public List<Carpeta> Hijas = new List<Carpeta>();
            public List<object[]> Archivos = new List<object[]>();      // nombre, texto, bom, modificado, error
            public List<string> Marcados = new List<string>();
            public List<object[]> Logos = new List<object[]>();         // nombre, base64, error
            public List<string[]> Accesos = new List<string[]>();       // nombre, destino
        }

        /* El JSON para el HTML y, para el programa, cada acceso directo encontrado: ruta relativa (con «\») → destino. */
        internal sealed class Resultado
        {
            public string Json;
            public List<KeyValuePair<string, string>> Accesos = new List<KeyValuePair<string, string>>();
        }

        /* excluir: carpetas (con «\» final) a las que un acceso directo no debe llevar, ni a algo dentro de ellas ni a algo que
           las contenga: la raíz y las de otros accesos directos ya seguidos. Así nada se lee dos veces ni se dan vueltas. */
        public static Resultado Leer(string carpeta, CancellationToken parar, IList<string> excluir)
        {
            /* Leer una carpeta es casi solo esperar al disco o a la red: con muchos hilos desde el principio (sin esperar a que el
               sistema los vaya sumando), una carpeta de red con 17 000 subcarpetas por VPN pasó de 110 s a 58 s. Más de 64 no ayudó. */
            ThreadPool.GetMinThreads(out var trabajo, out var es);
            if (trabajo < 64) ThreadPool.SetMinThreads(64, Math.Max(es, 64));
            var fuera = new List<string>(excluir) { ConBarra(carpeta) };
            var r = new Carpeta { Nombre = "" };
            Recorrer(new DirectoryInfo(carpeta), r, 0, parar, fuera);
            parar.ThrowIfCancellationRequested();
            var res = new Resultado();
            var carpetas = new List<object[]>();
            var archivos = new List<object[]>();
            var marcados = new List<object[]>();
            var logos = new List<object[]>();
            var accesos = new List<object[]>();
            Aplanar(r, -1, "", carpetas, archivos, marcados, logos, accesos, res.Accesos);
            res.Json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(new Dictionary<string, object>
            {
                ["carpetas"] = carpetas, ["archivos"] = archivos, ["marcados"] = marcados, ["logos"] = logos, ["accesos"] = accesos
            });
            return res;
        }

        static string ConBarra(string ruta) => ruta.EndsWith("\\") ? ruta : ruta + "\\";

        /* ¿Lleva a una de las carpetas de «fuera», a algo que está dentro o a algo que la contiene? */
        internal static bool Choca(string destino, IEnumerable<string> fuera)
        {
            var d = ConBarra(destino);
            foreach (var f in fuera)
                if (d.StartsWith(f, StringComparison.OrdinalIgnoreCase) || f.StartsWith(d, StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        static void Recorrer(DirectoryInfo dir, Carpeta c, int prof, CancellationToken parar, List<string> fuera)
        {
            if (parar.IsCancellationRequested) return;
            var subs = new List<KeyValuePair<DirectoryInfo, Carpeta>>();
            var nombres = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var accesos = new List<FileSystemInfo>();
            try
            {
                foreach (var h in dir.EnumerateFileSystemInfos())
                {
                    var nombre = h.Name;
                    nombres.Add(nombre);
                    if (h is DirectoryInfo d)
                    {
                        if (prof >= ProfMax || SeOmite(nombre)) continue;
                        // Uniones y enlaces simbólicos no se siguen: podrían salir de la raíz o dar vueltas.
                        // Las carpetas de Dropbox, OneDrive o iCloud también son puntos de reanálisis, pero sí se leen.
                        if ((h.Attributes & FileAttributes.ReparsePoint) != 0 && EsEnlace(h.FullName)) continue;
                        var hija = new Carpeta { Nombre = nombre };
                        c.Hijas.Add(hija);
                        subs.Add(new KeyValuePair<DirectoryInfo, Carpeta>(d, hija));
                    }
                    else if (Ventana.EsLogo(nombre)) c.Logos.Add(LeerLogo(h.FullName, nombre));
                    else if (nombre.EndsWith(".wip", StringComparison.OrdinalIgnoreCase)) c.Archivos.Add(LeerArchivo(h.FullName, nombre));
                    else if (Ventana.EsMarcado(nombre)) c.Marcados.Add(nombre);
                    else if (nombre.EndsWith(".lnk", StringComparison.OrdinalIgnoreCase) && prof < ProfMax) accesos.Add(h);
                }
                /* Los accesos directos, al final: su nombre no debe chocar con el de un archivo o una carpeta de verdad.
                   Leer el .lnk es rápido (está aquí); lo que puede tardar es su destino, y eso no se toca. */
                foreach (var h in accesos)
                {
                    var alias = h.Name.Substring(0, h.Name.Length - 4);
                    var destino = DestinoAcceso(h.FullName, out var esCarpeta);
                    if (destino == null || SeOmite(alias) || Choca(destino, fuera)) continue;
                    if (destino.EndsWith(".wip", StringComparison.OrdinalIgnoreCase))
                    {
                        if (Ventana.EsLogo(destino)) continue;
                        if (!alias.EndsWith(".wip", StringComparison.OrdinalIgnoreCase)) alias = Path.GetFileName(destino);
                    }
                    else if (!esCarpeta) continue;      // a un programa, un documento, una página…: no tiene tareas
                    if (!nombres.Add(alias)) continue;
                    c.Accesos.Add(new[] { alias, destino });
                }
            }
            catch (Exception ex) { c.Error = ex.Message; }
            if (subs.Count == 1) Recorrer(subs[0].Key, subs[0].Value, prof + 1, parar, fuera);
            else if (subs.Count > 1) Parallel.ForEach(subs, x => Recorrer(x.Key, x.Value, prof + 1, parar, fuera));
        }

        internal static object[] LeerUnWip(string ruta, string nombre) => LeerArchivo(ruta, nombre);

        /* Adónde lleva un .lnk (sin buscarlo si se movió: eso puede tardar), o null si no es una ruta de disco o de red.
           Si es una carpeta lo dice el propio .lnk, que guarda los atributos de su destino: no hace falta preguntarle al destino,
           que puede estar en un servidor lento. Un .lnk sin atributos (hecho a mano) se toma por carpeta si no tiene extensión. */
        static string DestinoAcceso(string lnk, out bool esCarpeta)
        {
            esCarpeta = false;
            object o = null;
            try
            {
                o = new ShellLink();
                ((System.Runtime.InteropServices.ComTypes.IPersistFile)o).Load(lnk, 0);
                var sb = new StringBuilder(1024);
                ((IShellLinkW)o).GetPath(sb, sb.Capacity, out var datos, 0);
                var r = sb.ToString();
                esCarpeta = datos.dwFileAttributes != 0 ? (datos.dwFileAttributes & 0x10) != 0 : r.Length > 0 && !Path.HasExtension(r.TrimEnd('\\'));
                if (r.Length == 0 || !Path.IsPathRooted(r)) return null;
                r = Path.GetFullPath(r);
                return r.Length > 3 ? r.TrimEnd('\\') : r;
            }
            catch (Exception) { return null; }
            finally { if (o != null) System.Runtime.InteropServices.Marshal.ReleaseComObject(o); }
        }

        [System.Runtime.InteropServices.ComImport, System.Runtime.InteropServices.Guid("00021401-0000-0000-C000-000000000046")]
        class ShellLink { }

        // Solo el primer método de IShellLinkW: los demás no hacen falta (el orden de la tabla es el de la interfaz).
        [System.Runtime.InteropServices.ComImport, System.Runtime.InteropServices.Guid("000214F9-0000-0000-C000-000000000046"),
         System.Runtime.InteropServices.InterfaceType(System.Runtime.InteropServices.ComInterfaceType.InterfaceIsIUnknown)]
        interface IShellLinkW
        {
            void GetPath([System.Runtime.InteropServices.Out, System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.LPWStr)] StringBuilder archivo,
                int largo, out WIN32_FIND_DATAW datos, uint opciones);
        }

        /* ¿El punto de reanálisis apunta a otro sitio? Las uniones (0xA0000003) y los enlaces simbólicos (0xA000000C) llevan
           el bit «name surrogate» (0x20000000) en su etiqueta; las carpetas sincronizadas con la nube (0x9000xxxx), no.
           FindFirstFile da la etiqueta en dwReserved0. Si no se puede saber, se trata como enlace y no se sigue. */
        static bool EsEnlace(string ruta)
        {
            if (ruta.Length >= 260) ruta = ruta.StartsWith(@"\\") ? @"\\?\UNC\" + ruta.Substring(2) : @"\\?\" + ruta;   // rutas largas
            var h = FindFirstFileW(ruta, out var datos);
            if (h == new IntPtr(-1)) return true;
            FindClose(h);
            return (datos.dwReserved0 & 0x20000000) != 0;
        }

        [System.Runtime.InteropServices.StructLayout(System.Runtime.InteropServices.LayoutKind.Sequential, CharSet = System.Runtime.InteropServices.CharSet.Unicode)]
        struct WIN32_FIND_DATAW
        {
            public uint dwFileAttributes;
            public System.Runtime.InteropServices.ComTypes.FILETIME ftCreationTime, ftLastAccessTime, ftLastWriteTime;
            public uint nFileSizeHigh, nFileSizeLow, dwReserved0, dwReserved1;
            [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.ByValTStr, SizeConst = 260)] public string cFileName;
            [System.Runtime.InteropServices.MarshalAs(System.Runtime.InteropServices.UnmanagedType.ByValTStr, SizeConst = 14)] public string cAlternateFileName;
        }
        [System.Runtime.InteropServices.DllImport("kernel32.dll", CharSet = System.Runtime.InteropServices.CharSet.Unicode, SetLastError = true)]
        static extern IntPtr FindFirstFileW(string nombre, out WIN32_FIND_DATAW datos);
        [System.Runtime.InteropServices.DllImport("kernel32.dll")]
        static extern bool FindClose(IntPtr h);

        static byte[] Bytes(string ruta)
        {
            using (var s = new FileStream(ruta, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var m = new MemoryStream()) { s.CopyTo(m); return m.ToArray(); }
        }

        static object[] LeerLogo(string ruta, string nombre)
        {
            try
            {
                if (new FileInfo(ruta).Length > LogoMax) return new object[] { nombre, "", Idioma.T("pesa más de 2 MB", "larger than 2 MB") };
                return new object[] { nombre, Convert.ToBase64String(Bytes(ruta)), null };
            }
            catch (Exception ex) { return new object[] { nombre, "", ex.Message }; }
        }

        static object[] LeerArchivo(string ruta, string nombre)
        {
            try
            {
                var b = Bytes(ruta);
                var bom = b.Length >= 3 && b[0] == 0xEF && b[1] == 0xBB && b[2] == 0xBF;
                var n = bom ? 3 : 0;
                return new object[] { nombre, Encoding.UTF8.GetString(b, n, b.Length - n), bom, Ventana.Modificado(ruta), null };
            }
            catch (Exception ex) { return new object[] { nombre, "", false, 0, ex.Message }; }
        }

        static void Aplanar(Carpeta c, int madre, string rel, List<object[]> carpetas, List<object[]> archivos, List<object[]> marcados,
            List<object[]> logos, List<object[]> accesos, List<KeyValuePair<string, string>> mapa)
        {
            var i = carpetas.Count;
            carpetas.Add(new object[] { c.Nombre, madre, c.Error });
            foreach (var a in c.Archivos) archivos.Add(new object[] { i, a[0], a[1], a[2], a[3], a[4] });
            foreach (var m in c.Marcados) marcados.Add(new object[] { i, m });
            foreach (var x in c.Logos) logos.Add(new object[] { i, x[0], x[1], x[2] });
            foreach (var x in c.Accesos)
            {
                accesos.Add(new object[] { i, x[0], x[1] });
                mapa.Add(new KeyValuePair<string, string>(rel.Length == 0 ? x[0] : rel + "\\" + x[0], x[1]));
            }
            foreach (var h in c.Hijas) Aplanar(h, i, rel.Length == 0 ? h.Nombre : rel + "\\" + h.Nombre, carpetas, archivos, marcados, logos, accesos, mapa);
        }
    }

    /* Las preferencias del HTML (tema, plegados…), en un archivo. Otra ventana puede haberlo cambiado: se relee antes de escribir. */
    sealed class Preferencias
    {
        readonly string ruta;
        readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        Dictionary<string, string> valores;

        public Preferencias(string ruta) { this.ruta = ruta; Releer(); }

        public string Json => json.Serialize(valores);

        void Releer()
        {
            try { valores = json.Deserialize<Dictionary<string, string>>(File.ReadAllText(ruta)); } catch { }      // aún no existe, o está dañado
            if (valores == null) valores = new Dictionary<string, string>();
        }

        public void Poner(string clave, string valor)
        {
            if (clave == null) return;
            Releer();
            valores[clave] = valor;
            try { File.WriteAllText(ruta, Json); } catch { }        // solo es comodidad
        }
    }
}
