using System.Drawing;
using System.Windows.Forms;

namespace Keeper.Provisioning;

internal static class PairingWindow
{
    internal static bool Show(string hotel, string key)
    {
        // The console can resume on an MTA pool thread after an Azure SQL await.
        bool scanned = false;
        Exception? failure = null;
        var thread = new Thread(() =>
        {
            try
            {
                var rows = Enrolment.Modules(hotel,key);
                const int scale = 7;
                int side = rows.Length * scale;
                using var image = new Bitmap(side,side);
                using (var graphics = Graphics.FromImage(image))
                {
                    graphics.Clear(Color.White);
                    for (int y=0;y<rows.Length;y++)
                        for (int x=0;x<rows.Length;x++)
                            if (rows[y][x]) graphics.FillRectangle(Brushes.Black,x*scale,y*scale,scale,scale);
                }
                using var dialog = new Form {
                    Text = "KEEPER | Connect authenticator",
                    StartPosition = FormStartPosition.CenterScreen,
                    FormBorderStyle = FormBorderStyle.FixedDialog,
                    MaximizeBox = false, MinimizeBox = false,
                    ClientSize = new Size(Math.Max(460,side+24),side+156),
                    BackColor = Color.White, AutoScroll = true
                };
                var width=dialog.ClientSize.Width;
                dialog.Controls.Add(new Label {
                    Text = $"KEEPER · {hotel}\nMicrosoft Authenticator → + → Other account → Scan QR code\nKeep this window private. Never share a screenshot.",
                    UseMnemonic=false, TextAlign=ContentAlignment.MiddleCenter,
                    Bounds=new Rectangle(8,4,width-16,74)
                });
                dialog.Controls.Add(new PictureBox {
                    Image=image, SizeMode=PictureBoxSizeMode.Normal,
                    Bounds=new Rectangle((width-side)/2,78,side,side)
                });
                var confirm=new Button {
                    Text="I scanned it", DialogResult=DialogResult.OK,
                    Bounds=new Rectangle(width-160,side+100,140,36),
                    BackColor=Color.FromArgb(105,55,175), ForeColor=Color.White, FlatStyle=FlatStyle.Flat
                };
                var cancel=new Button {
                    Text="Cancel",DialogResult=DialogResult.Cancel,
                    Bounds=new Rectangle(20,side+100,100,36)
                };
                dialog.Controls.AddRange(new Control[]{cancel,confirm});
                dialog.CancelButton=cancel;
                scanned=dialog.ShowDialog()==DialogResult.OK;
            }
            catch (Exception e) { failure=e; }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();
        if (failure!=null) throw new InvalidOperationException("Pairing window unavailable",failure);
        return scanned;
    }
}
