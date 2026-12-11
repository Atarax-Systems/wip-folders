using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace WipFolders
{
    /* Lee de una vez, en varios hilos, todas las carpetas y todos los .wip de la raíz. El resultado es el JSON que espera
       leerTodo() en el HTML: { carpetas: [[nombre, madre, error]], archivos: [[carpeta, nombre, texto, bom, modificado, error]],
       marcados: [[carpeta, nombre]], logos: [[carpeta, nombre, base64, error]] }, donde madre y carpeta son posiciones en «carpetas» (la 0 es la raíz). */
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
            public readonly List<Carpeta> Hijas = new List<Carpeta>();
            public readonly List<object[]> Archivos = new List<object[]>();      // nombre, texto, bom, modificado, error
            public readonly List<string> Marcados = new List<string>();
            public readonly List<object[]> Logos = new List<object[]>();         // nombre, base64, error
        }

        public static string Leer(string raiz)
        {
            var r = new Carpeta { Nombre = "" };
            Recorrer(new DirectoryInfo(raiz), r, 0);
            var carpetas = new List<object[]>();
            var archivos = new List<object[]>();
            var marcados = new List<object[]>();
            var logos = new List<object[]>();
            Aplanar(r, -1, carpetas, archivos, marcados, logos);
            return new JavaScriptSerializer { MaxJsonLength = int.MaxValue }.Serialize(
                new Dictionary<string, object> { ["carpetas"] = carpetas, ["archivos"] = archivos, ["marcados"] = marcados, ["logos"] = logos });
        }

        static void Recorrer(DirectoryInfo dir, Carpeta c, int prof)
        {
            var subs = new List<KeyValuePair<DirectoryInfo, Carpeta>>();
            try
            {
                foreach (var h in dir.EnumerateFileSystemInfos())
                {
                    var nombre = h.Name;
                    if (h is DirectoryInfo d)
                    {
                        if (prof >= ProfMax || SeOmite(nombre)) continue;
                        // Uniones y enlaces simbólicos no se siguen: podrían salir de la raíz o dar vueltas.
                        if ((h.Attributes & FileAttributes.ReparsePoint) != 0) continue;
                        var hija = new Carpeta { Nombre = nombre };
                        c.Hijas.Add(hija);
                        subs.Add(new KeyValuePair<DirectoryInfo, Carpeta>(d, hija));
                    }
                    else if (Ventana.EsLogo(nombre)) c.Logos.Add(LeerLogo(h.FullName, nombre));
                    else if (nombre.EndsWith(".wip", StringComparison.OrdinalIgnoreCase)) c.Archivos.Add(LeerArchivo(h.FullName, nombre));
                    else if (Ventana.EsMarcado(nombre)) c.Marcados.Add(nombre);
                }
            }
            catch (Exception ex) { c.Error = ex.Message; }
            if (subs.Count == 1) Recorrer(subs[0].Key, subs[0].Value, prof + 1);
            else if (subs.Count > 1) Parallel.ForEach(subs, x => Recorrer(x.Key, x.Value, prof + 1));
        }

        static byte[] Bytes(string ruta)
        {
            using (var s = new FileStream(ruta, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var m = new MemoryStream()) { s.CopyTo(m); return m.ToArray(); }
        }

        static object[] LeerLogo(string ruta, string nombre)
        {
            try
            {
                if (new FileInfo(ruta).Length > LogoMax) return new object[] { nombre, "", "pesa más de 2 MB" };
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

        static void Aplanar(Carpeta c, int madre, List<object[]> carpetas, List<object[]> archivos, List<object[]> marcados, List<object[]> logos)
        {
            var i = carpetas.Count;
            carpetas.Add(new object[] { c.Nombre, madre, c.Error });
            foreach (var a in c.Archivos) archivos.Add(new object[] { i, a[0], a[1], a[2], a[3], a[4] });
            foreach (var m in c.Marcados) marcados.Add(new object[] { i, m });
            foreach (var x in c.Logos) logos.Add(new object[] { i, x[0], x[1], x[2] });
            foreach (var h in c.Hijas) Aplanar(h, i, carpetas, archivos, marcados, logos);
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
