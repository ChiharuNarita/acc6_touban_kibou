using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using acc6_touban_kibou.Services;

var builder = WebApplication.CreateBuilder(args);

// サイトの入口のパス（appsettings.json の PathBase、例 /Acc6ToubanKibou）
var pathBase = builder.Configuration["PathBase"];

// 本番は nginx / Apache が https で受けて、このアプリ（http）へ中継する。
// 中継元が付ける X-Forwarded-Proto / X-Forwarded-For を信用し、元のアクセスが https だったことを分かるようにする
// （既定で信用するのは同じサーバー（127.0.0.1）からの中継だけ）
builder.Services.Configure<ForwardedHeadersOptions>(options =>
{
    options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
});

// ログイン状態やフォームの改ざん防止に使う鍵。本番では App_Data/keys に保存し、アプリを再起動してもログインが切れないようにする
if (!builder.Environment.IsDevelopment())
{
    builder.Services.AddDataProtection()
        .SetApplicationName("ToubanKibou")
        .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(builder.Environment.ContentRootPath, "App_Data", "keys")));
}

// Add services to the container.
builder.Services.AddControllersWithViews();
builder.Services.AddSingleton<AppStore>();
builder.Services.AddSingleton<UntenToubanDb>();
builder.Services.AddSingleton<StaffDirectory>();
builder.Services.AddSingleton<ShiftRequestStore>();
builder.Services.AddSingleton<PatrolShiftStore>();
builder.Services.AddSingleton<acc6_touban_kibou.Allocation.AllocationStore>();
builder.Services.AddSingleton<acc6_touban_kibou.Allocation.AllocationRunner>();
builder.Services.AddSession(options =>
{
    options.IdleTimeout = TimeSpan.FromHours(2);
    options.Cookie.HttpOnly = true;
    options.Cookie.IsEssential = true;
    // 同じサーバーのほかのアプリとログイン状態が混ざらないよう、名前を分け、入口のパスの下だけで使う
    options.Cookie.Name = ".ToubanKibou.Session";
    if (!string.IsNullOrEmpty(pathBase)) options.Cookie.Path = pathBase;
});

var app = builder.Build();

// 中継元（nginx / Apache）の情報を一番先に反映する
app.UseForwardedHeaders();

// 入口のパスの下で動かす（/Acc6ToubanKibou/Home/... のように受け、作るリンクにもこのパスを付ける）。ほかの処理より先に置く
if (!string.IsNullOrEmpty(pathBase)) app.UsePathBase(pathBase);

// Configure the HTTP request pipeline.
if (!app.Environment.IsDevelopment())
{
    app.UseExceptionHandler("/Home/Error");
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}

app.UseHttpsRedirection();
app.UseStaticFiles();

app.UseRouting();

app.UseSession();
app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");

app.Run();
