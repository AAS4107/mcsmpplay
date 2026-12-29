using Android.Content;
using Android.OS;
using Android.Views;
using Android.Widget;

namespace McsmpPlay.Mobile;

// Satın alınmış Minecraft (Bedrock) uygulamasına sunucuyu ekler. Sunucuda Geyser gerekir.
[Activity(Label = "MCsmpPLAY", MainLauncher = true)]
public class MainActivity : Activity
{
    protected override void OnCreate(Bundle? state)
    {
        base.OnCreate(state);
        var layout = new LinearLayout(this) { Orientation = Orientation.Vertical };
        layout.SetPadding(48, 96, 48, 48);
        layout.SetGravity(GravityFlags.CenterHorizontal);

        var title = new TextView(this) { Text = "MCsmpPLAY", TextSize = 32 };
        var host = new EditText(this) { Text = "MCsmpPLAY.aternos.me", Hint = "Bedrock adresi" };
        var port = new EditText(this) { Text = "19132", Hint = "Bedrock portu" };
        port.InputType = Android.Text.InputTypes.ClassNumber;
        var add = new Button(this) { Text = "Sunucuyu Minecraft'a ekle" };
        add.Click += (_, _) =>
        {
            var server = Android.Net.Uri.Encode($"MCsmpPLAY|{host.Text?.Trim()}:{port.Text?.Trim()}");
            try
            {
                StartActivity(new Intent(Intent.ActionView,
                    Android.Net.Uri.Parse($"minecraft://?addExternalServer={server}")));
            }
            catch (ActivityNotFoundException)
            {
                Toast.MakeText(this, "Minecraft yüklü değil.", ToastLength.Long)?.Show();
            }
        };
        foreach (var view in new View[] { title, host, port, add })
            layout.AddView(view, new LinearLayout.LayoutParams(ViewGroup.LayoutParams.MatchParent, ViewGroup.LayoutParams.WrapContent));
        SetContentView(layout);
    }
}
