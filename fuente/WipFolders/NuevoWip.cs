using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace WipFolders
{
    /// <summary>El editor de texto: Notepad++ si está instalado; si no, el Bloc de notas. No se usa el programa predeterminado
    /// de los .wip porque puede ser este mismo.</summary>
    static class Editor
    {
        public static void Abrir(string archivo)
        {
            Process.Start(new ProcessStartInfo(Programa(), "\"" + archivo + "\"") { UseShellExecute = false });
        }

        static string Programa()
        {
            const string clave = @"\SOFTWARE\Microsoft\Windows\CurrentVersion\App Paths\notepad++.exe";
            foreach (var raiz in new[] { "HKEY_CURRENT_USER", "HKEY_LOCAL_MACHINE" })
                if (Microsoft.Win32.Registry.GetValue(raiz + clave, "", null) is string r && File.Exists(r.Trim('"'))) return r.Trim('"');
            foreach (var v in new[] { "ProgramW6432", "ProgramFiles(x86)" })
            {
                var r = Path.Combine(Environment.GetEnvironmentVariable(v) ?? "", @"Notepad++\notepad++.exe");
                if (File.Exists(r)) return r;
            }
            return "notepad.exe";
        }
    }

    /// <summary>«WipFolders.exe --nuevo ruta»: lo llama «Nuevo → Tareas (.wip)» del Explorador (ver fuente\instalar.ps1).
    /// Pide el nombre, crea en esa carpeta el .wip con su título y una tarea, y lo abre con el editor de los .wip.</summary>
    static class NuevoWip
    {
        public static int Crear(string ruta)
        {
            try
            {
                ruta = Path.GetFullPath(ruta);
                var carpeta = Directory.Exists(ruta) ? ruta : Path.GetDirectoryName(ruta);
                using (var d = new PedirNombre(carpeta))
                {
                    if (d.ShowDialog() != DialogResult.OK) return 0;
                    var archivo = Path.Combine(carpeta, d.Nombre + ".wip");
                    var texto = "# " + d.Nombre + "\r\n\r\n- [ ] " + Idioma.T("Primera tarea", "First task") + "\r\n";
                    // CreateNew: si otro programa lo creó entretanto, no se pisa.
                    using (var s = new FileStream(archivo, FileMode.CreateNew))
                    using (var w = new StreamWriter(s, new UTF8Encoding(false))) w.Write(texto);
                    Editor.Abrir(archivo);
                }
                return 0;
            }
            catch (Exception ex)
            {
                MessageBox.Show(Idioma.T("No se pudo crear el archivo:\n\n", "The file could not be created:\n\n") + ex.Message, "WIP Folders", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }

        sealed class PedirNombre : Form
        {
            readonly string carpeta;
            readonly TextBox campo = new TextBox();
            public string Nombre { get; private set; }

            public PedirNombre(string carpeta)
            {
                this.carpeta = carpeta;
                Font = SystemFonts.MessageBoxFont;
                AutoScaleDimensions = new SizeF(96, 96);
                AutoScaleMode = AutoScaleMode.Dpi;
                Text = Idioma.T("Nuevo archivo .wip", "New .wip file");
                Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                FormBorderStyle = FormBorderStyle.FixedDialog;
                MaximizeBox = MinimizeBox = false;
                StartPosition = FormStartPosition.CenterScreen;
                TopMost = true;
                ClientSize = new Size(380, 116);
                var rotulo = new Label { Text = Idioma.T("Nombre y título:", "Name and title:"), AutoSize = true, Location = new Point(14, 14) };
                campo.SetBounds(16, 38, 348, 24);
                campo.Text = Libre(Idioma.T("Tareas", "Tasks"));
                var aceptar = new Button { Text = Idioma.T("Crear", "Create"), Size = new Size(88, 28), Location = new Point(180, 76) };
                var cancelar = new Button { Text = Idioma.T("Cancelar", "Cancel"), Size = new Size(88, 28), Location = new Point(276, 76), DialogResult = DialogResult.Cancel };
                aceptar.Click += (s, e) => Aceptar();
                Controls.AddRange(new Control[] { rotulo, campo, aceptar, cancelar });
                AcceptButton = aceptar;
                CancelButton = cancelar;
                Shown += (s, e) => { Activate(); campo.Focus(); campo.SelectAll(); };
            }

            string Libre(string nombre)
            {
                var n = nombre;
                for (var i = 2; File.Exists(Path.Combine(carpeta, n + ".wip")); i++) n = nombre + " " + i;
                return n;
            }

            void Aceptar()
            {
                var n = campo.Text.Trim();
                if (n.EndsWith(".wip", StringComparison.OrdinalIgnoreCase)) n = n.Substring(0, n.Length - 4);
                n = n.TrimEnd(' ', '.');
                var problema = n.Length == 0 ? Idioma.T("Escribe un nombre.", "Type a name.")
                    : n.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ? Idioma.T("El nombre no puede llevar \\ / : * ? \" < > |", "The name cannot contain \\ / : * ? \" < > |")
                    : File.Exists(Path.Combine(carpeta, n + ".wip")) || Directory.Exists(Path.Combine(carpeta, n + ".wip")) ? string.Format(Idioma.T("Ya existe «{0}.wip» en esta carpeta.", "“{0}.wip” already exists in this folder."), n)
                    : null;
                if (problema != null)
                {
                    MessageBox.Show(this, problema, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    campo.Focus();
                    campo.SelectAll();
                    return;
                }
                Nombre = n;
                DialogResult = DialogResult.OK;
            }
        }
    }
}
