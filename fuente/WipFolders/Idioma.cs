using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Web.Script.Serialization;
using Microsoft.Win32;

namespace WipFolders
{
    /* Idioma de los mensajes del programa: el que se eligió en la página (ES / EN, guardado en preferencias.json con la
       clave «wip-folders:idioma») o, si no se eligió, el de Windows: español si Windows está en español; si no, inglés.
       La página sigue la misma regla con navigator.language. */
    static class Idioma
    {
        internal const string Clave = "wip-folders:idioma";
        static string archivo = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WipFolders", "preferencias.json");
        static bool? en;

        // La ventana usa otras preferencias en la versión portátil: las indica aquí.
        internal static string Archivo { set { archivo = value; en = null; } }

        internal static bool En => en ?? (en = Detectar()).Value;

        // T("Cancelar", "Cancel"): el texto en el idioma activo.
        internal static string T(string es, string ing) => En ? ing : es;

        static bool Detectar()
        {
            try
            {
                var d = new JavaScriptSerializer().Deserialize<Dictionary<string, string>>(File.ReadAllText(archivo));
                if (d != null && d.TryGetValue(Clave, out var v))
                {
                    if (v == "en") return true;
                    if (v == "es") return false;
                }
            }
            catch { }       // sin preferencias todavía
            return CultureInfo.CurrentUICulture.TwoLetterISOLanguageName != "es";
        }

        /* Al cambiar de idioma en la página: los textos del menú «WIP Folders» del Explorador, que instalar.ps1 escribió
           en el idioma de entonces. La acción elegida es también el texto de la tarea que se agrega. Sin instalar, no hay menú. */
        internal static void Cambio()
        {
            en = null;
            try
            {
                using (var k = Registry.CurrentUser.OpenSubKey(@"Software\Classes\*\shell\WipFolders\shell", true))
                {
                    if (k == null) return;
                    foreach (var n in k.GetSubKeyNames())
                    {
                        string accion;
                        switch (n)
                        {
                            case "1revisar": accion = T("Revisar", "Review"); break;
                            case "2leer": accion = T("Leer", "Read"); break;
                            case "3responder": accion = T("Responder", "Reply"); break;
                            case "4firmar": accion = T("Firmar", "Sign"); break;
                            case "5otra": accion = ""; break;
                            default: continue;
                        }
                        using (var s = k.OpenSubKey(n, true))
                        using (var c = s?.OpenSubKey("command", true))
                        {
                            if (s == null || c == null) continue;
                            var orden = c.GetValue("") as string;
                            var i = orden?.IndexOf(" --tarea ", StringComparison.Ordinal) ?? -1;
                            if (i < 0) continue;
                            s.SetValue("MUIVerb", accion.Length > 0 ? accion : T("Otra tarea...", "Other task..."));
                            c.SetValue("", orden.Substring(0, i) + " --tarea \"" + accion + "\" \"%1\"");
                        }
                    }
                }
            }
            catch { }       // solo es comodidad: el menú sigue funcionando en el otro idioma
        }
    }
}
