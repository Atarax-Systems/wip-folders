using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Text;
using System.Windows.Forms;

namespace WipFolders
{
    /// <summary>«WipFolders.exe --tarea Revisar ruta»: lo llama el menú «WIP Folders» de los archivos en el Explorador
    /// (ver fuente\instalar.ps1). Pide el texto, el vencimiento y el .wip, y agrega al final de ese .wip la tarea con un
    /// enlace al archivo: «- [ ] Revisar [Informe](trabajo/Informe.docx) dd:2026-12-20».</summary>
    static class NuevaTarea
    {
        internal static string Recordado => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "WipFolders", "ultima-tarea.txt");

        public static int Crear(string accion, string ruta)
        {
            try
            {
                ruta = Path.GetFullPath(ruta.Trim('"'));
                if (!File.Exists(ruta)) throw new FileNotFoundException(Idioma.T("No existe:\n", "Not found:\n") + ruta);
                using (var d = new PedirTarea(accion, ruta))
                {
                    if (d.ShowDialog() != DialogResult.OK) return 0;
                    Agregar(d.Wip, Linea(d.Texto, ruta, d.Wip, d.Vence));
                    try { Directory.CreateDirectory(Path.GetDirectoryName(Recordado)); File.WriteAllText(Recordado, d.Wip); } catch { }   // solo es comodidad
                }
                return 0;
            }
            catch (Exception ex)
            {
                MessageBox.Show(Idioma.T("No se pudo agregar la tarea:\n\n", "The task could not be added:\n\n") + ex.Message, "WIP Folders", MessageBoxButtons.OK, MessageBoxIcon.Error);
                return 1;
            }
        }

        /* «- [ ] Revisar [Informe](trabajo/Informe.docx) dd:2026-12-20». El destino es relativo a la carpeta del .wip si
           el archivo está dentro de ella; si no, la ruta completa. Con espacios o paréntesis va entre «< >», como en el HTML. */
        internal static string Linea(string texto, string archivo, string wip, DateTime? vence)
        {
            var carpeta = Path.GetDirectoryName(wip).TrimEnd('\\') + "\\";
            var destino = archivo.StartsWith(carpeta, StringComparison.OrdinalIgnoreCase)
                ? archivo.Substring(carpeta.Length).Replace('\\', '/')
                : archivo;
            if (destino.IndexOfAny(new[] { ' ', '\t', '(', ')' }) >= 0) destino = "<" + destino + ">";
            var nombre = Path.GetFileNameWithoutExtension(archivo);
            if (nombre.Length == 0) nombre = Path.GetFileName(archivo);
            nombre = nombre.Replace('[', '(').Replace(']', ')');
            var linea = "- [ ] " + (texto.Length > 0 ? texto + " " : "") + "[" + nombre + "](" + destino + ")";
            if (vence.HasValue) linea += " dd:" + vence.Value.ToString("yyyy-MM-dd");
            return linea;
        }

        /* Al final del .wip, con sus mismos saltos de línea y su BOM. Si no existe, se crea con un título. Se escribe en un
           temporal y se reemplaza: si algo falla, el .wip queda como estaba. */
        static void Agregar(string wip, string linea)
        {
            if (!File.Exists(wip))
            {
                var titulo = "# " + Path.GetFileNameWithoutExtension(wip) + "\r\n\r\n";
                using (var s = new FileStream(wip, FileMode.CreateNew))
                using (var w = new StreamWriter(s, new UTF8Encoding(false))) w.Write(titulo + linea + "\r\n");
                return;
            }
            var bytes = File.ReadAllBytes(wip);
            var bom = bytes.Length >= 3 && bytes[0] == 0xEF && bytes[1] == 0xBB && bytes[2] == 0xBF;
            var texto = new UTF8Encoding(false).GetString(bytes, bom ? 3 : 0, bytes.Length - (bom ? 3 : 0));
            var salto = texto.Contains("\r\n") || !texto.Contains("\n") ? "\r\n" : "\n";
            if (texto.Length > 0 && !texto.EndsWith("\n")) texto += salto;
            texto += linea + salto;
            var tmp = wip + "." + Guid.NewGuid().ToString("N").Substring(0, 8) + ".tmp";
            File.WriteAllText(tmp, texto, new UTF8Encoding(bom));
            try { File.Replace(tmp, wip, null, true); }
            catch (IOException) { File.Copy(tmp, wip, true); File.Delete(tmp); }
        }

        /* Los .wip donde puede ir: los de la carpeta del archivo y los de cada carpeta de arriba, del más cercano al más lejano,
           y el último elegido. Los logos («.svg.wip») no son listas. */
        static List<string> Candidatos(string archivo)
        {
            var lista = new List<string>();
            var vistos = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            for (var d = new DirectoryInfo(Path.GetDirectoryName(archivo)); d != null && lista.Count < 40; d = d.Parent)
            {
                string[] wips;
                try { wips = Directory.GetFiles(d.FullName, "*.wip"); }
                catch (Exception) { continue; }       // sin permiso, unidad desconectada…
                Array.Sort(wips, StringComparer.CurrentCultureIgnoreCase);
                foreach (var w in wips)
                    if (w.EndsWith(".wip", StringComparison.OrdinalIgnoreCase) && !Ventana.EsLogo(w) && vistos.Add(w)) lista.Add(w);
            }
            return lista;
        }

        static string UltimoWip()
        {
            try { var r = File.ReadAllText(Recordado).Trim(); return File.Exists(r) ? r : null; }
            catch { return null; }
        }

        sealed class PedirTarea : Form
        {
            readonly string archivo;
            readonly ComboBox texto = new ComboBox();
            readonly CheckBox conFecha = new CheckBox();
            readonly DateTimePicker fecha = new DateTimePicker();
            readonly ComboBox destino = new ComboBox();
            readonly List<string> rutas = new List<string>();
            readonly Label muestra = new Label();
            public string Texto { get; private set; }
            public string Wip { get; private set; }
            public DateTime? Vence { get; private set; }

            static string[] Acciones => Idioma.En
                ? new[] { "Review", "Read", "Reply", "Sign", "Send", "Print" }
                : new[] { "Revisar", "Leer", "Responder", "Firmar", "Enviar", "Imprimir" };

            public PedirTarea(string accion, string archivo)
            {
                this.archivo = archivo;
                Font = SystemFonts.MessageBoxFont;
                AutoScaleDimensions = new SizeF(96, 96);
                AutoScaleMode = AutoScaleMode.Dpi;
                Text = Idioma.T("WIP Folders: nueva tarea", "WIP Folders: new task");
                Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                FormBorderStyle = FormBorderStyle.FixedDialog;
                MaximizeBox = MinimizeBox = false;
                StartPosition = FormStartPosition.CenterScreen;
                TopMost = true;
                ClientSize = new Size(500, 216);

                var y = 12;
                Controls.Add(new Label { Text = Idioma.T("Archivo:  ", "File:  ") + Path.GetFileName(archivo), AutoEllipsis = true, Bounds = new Rectangle(14, y, 472, 20) });
                y += 28;
                Controls.Add(new Label { Text = Idioma.T("Tarea:", "Task:"), AutoSize = true, Location = new Point(14, y + 4) });
                texto.SetBounds(110, y, 376, 24);
                texto.DropDownStyle = ComboBoxStyle.DropDown;
                texto.Items.AddRange(Acciones);
                texto.Text = accion ?? "";
                Controls.Add(texto);
                y += 34;
                conFecha.Text = Idioma.T("Vence:", "Due:");
                conFecha.AutoSize = true;
                conFecha.Location = new Point(14, y + 3);
                fecha.SetBounds(110, y, 160, 24);
                fecha.Format = DateTimePickerFormat.Short;
                fecha.Value = DateTime.Today.AddDays(1);
                fecha.Enabled = false;
                conFecha.CheckedChanged += (s, e) => { fecha.Enabled = conFecha.Checked; Mostrar(); };
                fecha.ValueChanged += (s, e) => Mostrar();
                Controls.AddRange(new Control[] { conFecha, fecha });
                y += 34;
                Controls.Add(new Label { Text = Idioma.T("En el archivo:", "In file:"), AutoSize = true, Location = new Point(14, y + 4) });
                destino.SetBounds(110, y, 376, 24);
                destino.DropDownStyle = ComboBoxStyle.DropDownList;
                Controls.Add(destino);
                y += 34;
                muestra.SetBounds(14, y, 472, 28);
                muestra.ForeColor = SystemColors.GrayText;
                muestra.AutoEllipsis = true;
                Controls.Add(muestra);

                var aceptar = new Button { Text = Idioma.T("Agregar", "Add"), Size = new Size(96, 28), Location = new Point(286, 176) };
                var cancelar = new Button { Text = Idioma.T("Cancelar", "Cancel"), Size = new Size(96, 28), Location = new Point(390, 176), DialogResult = DialogResult.Cancel };
                aceptar.Click += (s, e) => Aceptar();
                Controls.AddRange(new Control[] { aceptar, cancelar });
                AcceptButton = aceptar;
                CancelButton = cancelar;

                LlenarDestinos();
                texto.TextChanged += (s, e) => Mostrar();
                destino.SelectedIndexChanged += (s, e) => { if (destino.SelectedIndex == rutas.Count) Otro(); Mostrar(); };
                Mostrar();
                Shown += (s, e) =>
                {
                    Activate();
                    texto.Focus();
                    // «Otra tarea…» llega sin acción: se escribe. Con acción, queda seleccionada por si se quiere cambiar.
                    texto.SelectionStart = texto.Text.Length;
                    texto.SelectionLength = 0;
                };
            }

            /* Los .wip cercanos; si no hay ninguno, uno nuevo en la carpeta del archivo. Al final, «Otro…». */
            void LlenarDestinos(string elegido = null)
            {
                var ultimo = UltimoWip();
                if (rutas.Count == 0)
                {
                    rutas.AddRange(Candidatos(archivo));
                    if (ultimo != null && !rutas.Exists(r => r.Equals(ultimo, StringComparison.OrdinalIgnoreCase))) rutas.Add(ultimo);
                    if (rutas.Count == 0) rutas.Add(Path.Combine(Path.GetDirectoryName(archivo), Idioma.T("Tareas.wip", "Tasks.wip")));
                }
                if (elegido != null && !rutas.Exists(r => r.Equals(elegido, StringComparison.OrdinalIgnoreCase))) rutas.Insert(0, elegido);
                destino.BeginUpdate();
                destino.Items.Clear();
                foreach (var r in rutas) destino.Items.Add(Rotulo(r));
                destino.Items.Add(Idioma.T("Otro…", "Other…"));
                destino.EndUpdate();
                // El elegido; si no, el último usado si está cerca; si no, el más cercano.
                var i = rutas.FindIndex(r => r.Equals(elegido ?? ultimo ?? "", StringComparison.OrdinalIgnoreCase));
                destino.SelectedIndex = i >= 0 ? i : 0;
            }

            /* «tareas.wip — D:\Proyecto», o «(nuevo)» si aún no existe. */
            static string Rotulo(string wip) =>
                Path.GetFileName(wip) + (File.Exists(wip) ? "" : Idioma.T(" (nuevo)", " (new)")) + "  —  " + Path.GetDirectoryName(wip);

            int anterior;
            void Otro()
            {
                using (var d = new OpenFileDialog())
                {
                    d.Title = Idioma.T("Archivo de tareas", "Task file");
                    d.Filter = Idioma.T("Tareas (*.wip)|*.wip", "Tasks (*.wip)|*.wip");
                    d.CheckFileExists = false;
                    d.InitialDirectory = Path.GetDirectoryName(archivo);
                    d.RestoreDirectory = true;
                    if (d.ShowDialog(this) == DialogResult.OK)
                    {
                        var r = d.FileName.EndsWith(".wip", StringComparison.OrdinalIgnoreCase) ? d.FileName : d.FileName + ".wip";
                        LlenarDestinos(Path.GetFullPath(r));
                    }
                    else destino.SelectedIndex = anterior < rutas.Count ? anterior : 0;
                }
                anterior = destino.SelectedIndex;
            }

            void Mostrar()
            {
                if (destino.SelectedIndex < 0 || destino.SelectedIndex >= rutas.Count) return;
                anterior = destino.SelectedIndex;
                muestra.Text = Linea(texto.Text.Trim(), archivo, rutas[destino.SelectedIndex], conFecha.Checked ? fecha.Value.Date : (DateTime?)null);
            }

            void Aceptar()
            {
                var t = texto.Text.Trim().Replace("\r", " ").Replace("\n", " ");
                if (destino.SelectedIndex < 0 || destino.SelectedIndex >= rutas.Count) return;
                var w = rutas[destino.SelectedIndex];
                if (Ventana.EsLogo(w))
                {
                    MessageBox.Show(this, Idioma.T("Los logos («.svg.wip») no son listas de tareas.", "Logos (“.svg.wip”) are not task lists."), Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                Texto = t;
                Wip = w;
                Vence = conFecha.Checked ? fecha.Value.Date : (DateTime?)null;
                DialogResult = DialogResult.OK;
            }
        }
    }
}
