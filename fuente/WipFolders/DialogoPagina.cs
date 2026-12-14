using System;
using System.Drawing;
using System.Windows.Forms;
using Microsoft.Web.WebView2.Core;

namespace WipFolders
{
    /* alert, confirm y prompt de la página. Los de WebView2 dicen «wip.example dice» y traen los botones en el idioma
       de Windows; estos llevan el título «WIP Folders» y los botones en el idioma elegido con ES / EN. */
    static class DialogoPagina
    {
        internal static void Conectar(CoreWebView2 web, Form duenio)
        {
            web.Settings.AreDefaultScriptDialogsEnabled = false;
            web.ScriptDialogOpening += (s, a) =>
            {
                var aplazo = a.GetDeferral();
                // Fuera del evento: un diálogo modal dentro de él bloquearía a WebView2.
                duenio.BeginInvoke(new Action(() =>
                {
                    try
                    {
                        using (var d = new Ventana(a.Kind, a.Message, a.DefaultText))
                            if (d.ShowDialog(duenio) == DialogResult.OK)
                            {
                                if (a.Kind == CoreWebView2ScriptDialogKind.Prompt) a.ResultText = d.Texto;
                                a.Accept();
                            }
                    }
                    finally { aplazo.Complete(); }
                }));
            };
        }

        sealed class Ventana : Form
        {
            readonly TextBox campo;
            public string Texto => campo?.Text ?? "";

            public Ventana(CoreWebView2ScriptDialogKind tipo, string mensaje, string predeterminado)
            {
                Font = SystemFonts.MessageBoxFont;
                AutoScaleDimensions = new SizeF(96, 96);
                AutoScaleMode = AutoScaleMode.Dpi;
                Text = "WIP Folders";
                Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath);
                FormBorderStyle = FormBorderStyle.FixedDialog;
                MaximizeBox = MinimizeBox = false;
                ShowInTaskbar = false;
                StartPosition = FormStartPosition.CenterParent;
                AutoSize = true;
                AutoSizeMode = AutoSizeMode.GrowAndShrink;

                var tabla = new TableLayoutPanel
                {
                    AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, ColumnCount = 1,
                    Padding = new Padding(10), MinimumSize = new Size(340, 0)
                };
                tabla.Controls.Add(new Label
                {
                    Text = mensaje ?? "", AutoSize = true, MaximumSize = new Size(440, 0), Margin = new Padding(4, 4, 4, 12)
                });
                if (tipo == CoreWebView2ScriptDialogKind.Prompt)
                {
                    campo = new TextBox { Text = predeterminado ?? "", Width = 440, Margin = new Padding(4, 0, 4, 12) };
                    tabla.Controls.Add(campo);
                }
                var botones = new FlowLayoutPanel
                {
                    AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, FlowDirection = FlowDirection.RightToLeft,
                    Anchor = AnchorStyles.Right, Margin = new Padding(0), WrapContents = false
                };
                // De derecha a izquierda: Cancelar a la derecha y Aceptar a su izquierda, como en Windows.
                var aceptar = new Button { Text = Idioma.T("Aceptar", "OK"), Size = new Size(88, 28), DialogResult = DialogResult.OK };
                if (tipo == CoreWebView2ScriptDialogKind.Alert) CancelButton = aceptar;
                else
                {
                    var cancelar = new Button { Text = Idioma.T("Cancelar", "Cancel"), Size = new Size(88, 28), DialogResult = DialogResult.Cancel };
                    botones.Controls.Add(cancelar);
                    CancelButton = cancelar;
                }
                botones.Controls.Add(aceptar);
                AcceptButton = aceptar;
                tabla.Controls.Add(botones);
                Controls.Add(tabla);
                Shown += (s, e) =>
                {
                    if (campo != null) { campo.Focus(); campo.SelectAll(); }
                    else aceptar.Focus();
                };
            }
        }
    }
}
