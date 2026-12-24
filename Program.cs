using Microsoft.Data.Sqlite;
using System.Globalization;
using System.Text;

var app = WebApplication.Create(args);
var cs = new SqliteConnectionStringBuilder { DataSource = Path.Combine(app.Environment.ContentRootPath, "splitflow.db") }.ToString();
var ru = CultureInfo.GetCultureInfo("ru-RU");
InitDb();

app.MapGet("/", () => Html(Safe(() => Page(null))));
app.MapPost("/add", async (HttpContext ctx) =>
{
    try
    {
        var f = await ctx.Request.ReadFormAsync();
        var title = f["title"].ToString().Trim();
        long.TryParse(f["amount"], out var amount);
        long.TryParse(f["paidBy"], out var paidBy);
        if (title.Length == 0 || title.Length > 100) return Html(Safe(() => Page("Название: от 1 до 100 символов.")));
        if (amount <= 0 || amount > 10_000_000) return Html(Safe(() => Page("Сумма: от 1 до 10 000 000 ₽.")));
        using var db = new SqliteConnection(cs);
        db.Open();
        using (var check = db.CreateCommand())
        {
            check.CommandText = "SELECT COUNT(*) FROM participants WHERE id=$id";
            check.Parameters.AddWithValue("$id", paidBy);
            if ((long)check.ExecuteScalar()! == 0) return Html(Safe(() => Page("Выберите участника из списка.")));
        }
        using (var c = db.CreateCommand())
        {
            c.CommandText = "INSERT INTO expenses(title,amount,paid_by,created_at) VALUES($t,$a,$p,$d)";
            c.Parameters.AddWithValue("$t", title);
            c.Parameters.AddWithValue("$a", amount);
            c.Parameters.AddWithValue("$p", paidBy);
            c.Parameters.AddWithValue("$d", DateTime.Now.ToString("yyyy-MM-dd HH:mm"));
            c.ExecuteNonQuery();
        }
        return Results.Redirect("/");
    }
    catch (Exception ex) { return Html(Safe(() => Page("Ошибка: " + ex.Message))); }
});
app.Run();

IResult Html(string s) => Results.Content(s, "text/html; charset=utf-8");
string Esc(string s) => System.Net.WebUtility.HtmlEncode(s);
string Money(long v) => v.ToString("N0", ru) + " ₽";
string Safe(Func<string> f)
{
    try { return f(); }
    catch (Exception ex) { return "<!doctype html><meta charset=utf-8><body style='background:#000;color:#ff5c7a;font-family:monospace;padding:40px'><h2>Ошибка</h2><pre>" + Esc(ex.ToString()) + "</pre><a style='color:#00e5a0' href=/>На главную</a></body>"; }
}

void InitDb()
{
    using var db = new SqliteConnection(cs);
    db.Open();
    using var c = db.CreateCommand();
    c.CommandText = "CREATE TABLE IF NOT EXISTS participants(id INTEGER PRIMARY KEY AUTOINCREMENT,name TEXT NOT NULL);CREATE TABLE IF NOT EXISTS expenses(id INTEGER PRIMARY KEY AUTOINCREMENT,title TEXT NOT NULL,amount INTEGER NOT NULL,paid_by INTEGER NOT NULL,created_at TEXT NOT NULL,FOREIGN KEY(paid_by) REFERENCES participants(id));";
    c.ExecuteNonQuery();
    c.CommandText = "SELECT COUNT(*) FROM participants";
    if ((long)c.ExecuteScalar()! == 0)
    {
        c.CommandText = "INSERT INTO participants(name) VALUES('Иван'),('Алексей'),('Магомед'),('Тимур');";
        c.ExecuteNonQuery();
    }
    c.CommandText = "SELECT COUNT(*) FROM expenses";
    if ((long)c.ExecuteScalar()! == 0)
    {
        c.CommandText = "INSERT INTO expenses(title,amount,paid_by,created_at) VALUES('Продукты на неделю',4200,1,'2026-12-18 12:30'),('Такси до офиса',1600,2,'2026-12-19 09:10'),('Ужин в кафе',5600,3,'2026-12-20 20:00'),('Кофе с собой',890,4,'2026-12-21 08:45'),('Кино на четверых',2400,1,'2026-12-22 19:20'),('Бензин',3100,2,'2026-12-24 17:05');";
        c.ExecuteNonQuery();
    }
}

string Page(string? error)
{
    using var db = new SqliteConnection(cs);
    db.Open();
    var people = new List<(long Id, string Name)>();
    using (var c = db.CreateCommand())
    {
        c.CommandText = "SELECT id,name FROM participants ORDER BY id";
        using var r = c.ExecuteReader();
        while (r.Read()) people.Add((r.GetInt64(0), r.GetString(1)));
    }
    var rows = new List<(string Title, long Amount, long PaidBy, string Payer, string Date)>();
    using (var c = db.CreateCommand())
    {
        c.CommandText = "SELECT e.title,e.amount,e.paid_by,p.name,e.created_at FROM expenses e JOIN participants p ON p.id=e.paid_by ORDER BY e.id DESC";
        using var r = c.ExecuteReader();
        while (r.Read()) rows.Add((r.GetString(0), r.GetInt64(1), r.GetInt64(2), r.GetString(3), r.GetString(4)));
    }
    var b = people.ToDictionary(p => p.Id, _ => 0L);
    if (people.Count > 0)
        foreach (var e in rows)
        {
            var share = e.Amount / people.Count;
            var rem = e.Amount % people.Count;
            b[e.PaidBy] -= e.Amount;
            for (var k = 0; k < people.Count; k++) b[people[k].Id] += share + (k < rem ? 1 : 0);
        }
    var debt = b.Where(x => x.Value > 0).Select(x => (people.First(p => p.Id == x.Key).Name, x.Value)).ToList();
    var cred = b.Where(x => x.Value < 0).Select(x => (people.First(p => p.Id == x.Key).Name, -x.Value)).ToList();
    var tr = new List<(string From, string To, long Sum)>();
    int i = 0, j = 0;
    while (i < debt.Count && j < cred.Count)
    {
        var s = Math.Min(debt[i].Item2, cred[j].Item2);
        tr.Add((debt[i].Item1, cred[j].Item1, s));
        debt[i] = (debt[i].Item1, debt[i].Item2 - s);
        cred[j] = (cred[j].Item1, cred[j].Item2 - s);
        if (debt[i].Item2 == 0) i++;
        if (cred[j].Item2 == 0) j++;
    }
    var total = rows.Sum(e => e.Amount);
    var maxAbs = b.Values.Select(Math.Abs).DefaultIfEmpty(0).Max();
    string[] hue = { "#00e5a0", "#3d7bff", "#a855f7", "#ffb020", "#ff3b5c", "#22d3ee" };
    string Color(long id) => hue[(int)((Math.Max(1, id) - 1) % hue.Length)];

    var sb = new StringBuilder();
    sb.Append("<!doctype html><html lang=ru><head><meta charset=utf-8><meta name=viewport content='width=device-width,initial-scale=1'><meta name=color-scheme content=dark><title>Ramazanov — сплиттер счетов</title><style>").Append(Theme.Css).Append("</style></head><body>");
    sb.Append("<div class=glow><i class=g1></i><i class=g2></i><i class=g3></i></div>");
    sb.Append("<nav><div class=navin><a class=brand href=/><span class=mark>₽</span><span>RAMAZANOV<em>splitter</em></span></a><div class=links><a href=#add>Расход</a><a href=#bal>Балансы</a><a href=#tr>Переводы</a><a href=#hist>История</a></div><a class=cta href=#add>＋ Добавить</a></div></nav><main>");
    sb.Append("<section class=hero><div class=tag><i class=dot></i>Общий счёт · декабрь 2026</div>");
    sb.Append($"<h1>Всего потрачено<span class=big>{Money(total)}</span></h1>");
    sb.Append($"<p class=lead>Каждый расход делится поровну между {people.Count} участниками. Остаток раздаётся по 1 ₽, встречные долги схлопываются в минимальный набор переводов.</p><div class=crew>");
    foreach (var p in people)
        sb.Append($"<div class=chip><span class=av style='--c:{Color(p.Id)}'>{Esc(p.Name.Length > 0 ? p.Name[..1] : "?")}</span>{Esc(p.Name)}</div>");
    sb.Append("</div></section>");
    sb.Append("<div class=stats>");
    sb.Append($"<div class='stat s1'><span>Расходов</span><b>{rows.Count}</b><em>записей в книге</em></div>");
    sb.Append($"<div class='stat s2'><span>Участников</span><b>{people.Count}</b><em>делят поровну</em></div>");
    sb.Append($"<div class='stat s3'><span>Средний чек</span><b>{(rows.Count > 0 ? Money(total / rows.Count) : "0 ₽")}</b><em>на покупку</em></div>");
    sb.Append($"<div class='stat s4'><span>Переводов</span><b>{tr.Count}</b><em>чтобы закрыть всё</em></div></div>");
    if (error != null) sb.Append($"<div class=err>⚠ {Esc(error)}</div>");
    sb.Append("<section id=add class=card><div class=chead><i style='--c:#00e5a0'></i><h2>Новый расход</h2><span class=hint>мгновенный пересчёт</span></div>");
    sb.Append("<form method=post action=/add><div class=frow><label class='f grow'><span>Название</span><input name=title maxlength=100 placeholder='Например: продукты на неделю' required></label>");
    sb.Append("<label class='f sum'><span>Сумма, ₽</span><input name=amount type=number min=1 max=10000000 placeholder=0 required></label>");
    sb.Append("<label class='f who'><span>Кто оплатил</span><select name=paidBy>");
    foreach (var p in people) sb.Append($"<option value='{p.Id}'>{Esc(p.Name)}</option>");
    sb.Append("</select></label><button class=submit type=submit>Добавить <span>→</span></button></div></form></section>");
    sb.Append("<div class=cols><section id=bal class=card><div class=chead><i style='--c:#3d7bff'></i><h2>Балансы</h2><span class=hint>кто в плюсе, кто в минусе</span></div>");
    if (people.Count == 0) sb.Append("<div class=empty>Нет участников.</div>");
    foreach (var p in people)
    {
        var v = b[p.Id];
        var pct = maxAbs == 0 ? 0 : (int)(Math.Abs(v) * 100 / maxAbs);
        var cls = v > 0 ? "neg" : v < 0 ? "pos" : "flat";
        var txt = v > 0 ? "должен " + Money(v) : v < 0 ? "ему должны " + Money(-v) : "рассчитан";
        sb.Append($"<div class=brow><div class=btop><span class=bname><i class=pin style='--c:{Color(p.Id)}'></i>{Esc(p.Name)}</span><span class='bval {cls}'>{txt}</span></div><div class=track><div class='fill {cls}' style='width:{pct}%'></div></div></div>");
    }
    sb.Append("</section><section id=tr class=card><div class=chead><i style='--c:#ff3b5c'></i><h2>Переводы</h2><span class=hint>минимальный набор</span></div>");
    if (tr.Count == 0) sb.Append("<div class='empty good'>✦ Все рассчитались — переводы не нужны.</div>");
    else
    {
        var n = 1;
        foreach (var t in tr)
            sb.Append($"<div class=trow><span class=num>{n++:00}</span><span class=from>{Esc(t.From)}</span><span class=arrow><i></i>→</span><span class=to>{Esc(t.To)}</span><span class=tsum>{Money(t.Sum)}</span></div>");
        sb.Append($"<p class=note>Каждый шаг обнуляет хотя бы одного участника, поэтому итог — <b>{tr.Count}</b> операций вместо {Math.Max(0, people.Count * (people.Count - 1) / 2)} встречных.</p>");
    }
    sb.Append("</section></div>");
    sb.Append("<section id=hist class=card><div class=chead><i style='--c:#ffb020'></i><h2>История расходов</h2><span class=hint>всего записей: " + rows.Count + "</span></div>");
    if (rows.Count == 0) sb.Append("<div class=empty>Пока нет расходов — добавьте первый.</div>");
    else
    {
        sb.Append("<div class=tw><table><thead><tr><th>Название</th><th class=r>Сумма</th><th>Оплатил</th><th>Дата</th></tr></thead><tbody>");
        foreach (var e in rows)
            sb.Append($"<tr><td class=ttl><i class=pin style='--c:{Color(e.PaidBy)}'></i>{Esc(e.Title)}</td><td class='r amt'>{Money(e.Amount)}</td><td>{Esc(e.Payer)}</td><td class=dt>{Esc(e.Date)}</td></tr>");
        sb.Append($"</tbody></table></div><div class=tfoot><span>Записей: <b>{rows.Count}</b></span><span>Сумма: <b>{Money(total)}</b></span></div>");
    }
    sb.Append("</section><footer><span>Ramazanov · сплиттер счетов для компании</span><span class=zero>Инвариант: Σ балансов = 0 ₽</span></footer></main></body></html>");
    return sb.ToString();
}

static class Theme
{
    public const string Css = @"

:root{--line:#1b1b23;--line2:#2a2a35;--text:#f3f4f8;--muted:#8b8b99;--dim:#5e5e6d;--mint:#00e5a0;--blue:#3d7bff;--violet:#a855f7;--amber:#ffb020;--red:#ff3b5c}
*{box-sizing:border-box;margin:0;padding:0}
html{scroll-behavior:smooth}
body{background:#000;color:var(--text);font-family:'Segoe UI',system-ui,-apple-system,Roboto,sans-serif;min-height:100vh;overflow-x:hidden;-webkit-font-smoothing:antialiased}
.glow{position:fixed;inset:0;z-index:0;pointer-events:none;overflow:hidden}
.glow i{position:absolute;display:block;border-radius:50%;filter:blur(100px);opacity:.24}
.g1{width:52vw;height:52vw;left:-14vw;top:-16vw;background:radial-gradient(circle,#00e5a0,transparent 66%);animation:f1 28s ease-in-out infinite}
.g2{width:46vw;height:46vw;right:-12vw;top:5vh;background:radial-gradient(circle,#3d7bff,transparent 66%);animation:f2 34s ease-in-out infinite}
.g3{width:42vw;height:42vw;left:28vw;bottom:-20vw;background:radial-gradient(circle,#a855f7,transparent 66%);animation:f1 40s ease-in-out infinite reverse}
@keyframes f1{0%,100%{transform:translate(0,0)}50%{transform:translate(7vw,6vh)}}
@keyframes f2{0%,100%{transform:translate(0,0)}50%{transform:translate(-6vw,9vh)}}
nav{position:fixed;top:0;left:0;right:0;z-index:50;height:62px;background:rgba(0,0,0,.76);backdrop-filter:blur(18px);border-bottom:1px solid var(--line)}
.navin{max-width:1080px;margin:0 auto;height:100%;padding:0 20px;display:flex;align-items:center;gap:18px}
.brand{display:flex;align-items:center;gap:10px;text-decoration:none;color:var(--text);font-weight:800;letter-spacing:.14em;font-size:13.5px;line-height:1.1}
.brand em{display:block;font-style:normal;font-weight:500;letter-spacing:.26em;font-size:9px;color:var(--dim)}
.mark{width:32px;height:32px;border-radius:10px;display:grid;place-items:center;font-size:16px;color:#000;background:linear-gradient(135deg,var(--mint),var(--blue));box-shadow:0 0 20px rgba(0,229,160,.35)}
.links{display:flex;gap:2px;margin-left:auto}
.links a{color:var(--muted);text-decoration:none;font-size:13.5px;padding:8px 12px;border-radius:9px;transition:.18s}
.links a:hover{color:var(--text);background:#101017}
.cta{text-decoration:none;font-size:13px;font-weight:700;color:#000;padding:9px 16px;border-radius:10px;background:linear-gradient(135deg,var(--mint),var(--blue));transition:.18s;white-space:nowrap}
.cta:hover{transform:translateY(-1px);box-shadow:0 8px 24px rgba(61,123,255,.34)}
main{position:relative;z-index:2;max-width:1080px;margin:0 auto;padding:96px 20px 54px}
section{scroll-margin-top:80px}
.hero{margin-bottom:26px;animation:rise .55s both}
.tag{display:inline-flex;align-items:center;gap:8px;font-size:11px;letter-spacing:.16em;text-transform:uppercase;color:var(--muted);border:1px solid var(--line2);background:#08080c;padding:6px 12px;border-radius:99px}
.dot{width:7px;height:7px;border-radius:50%;background:var(--mint);animation:pulse 2.4s infinite}
@keyframes pulse{0%{box-shadow:0 0 0 0 rgba(0,229,160,.55)}70%{box-shadow:0 0 0 9px rgba(0,229,160,0)}100%{box-shadow:0 0 0 0 rgba(0,229,160,0)}}
h1{margin:16px 0 12px;font-size:17px;font-weight:500;color:var(--muted)}
.big{display:block;margin-top:6px;font-size:clamp(40px,7vw,72px);font-weight:800;letter-spacing:-.02em;line-height:1.04;background:linear-gradient(100deg,#fff 6%,var(--mint) 38%,var(--blue) 68%,var(--violet) 96%);-webkit-background-clip:text;background-clip:text;color:transparent}
.lead{max-width:620px;color:var(--muted);font-size:14px;line-height:1.7}
.crew{display:flex;flex-wrap:wrap;gap:8px;margin-top:18px}
.chip{display:flex;align-items:center;gap:8px;background:#0a0a0f;border:1px solid var(--line);padding:5px 13px 5px 5px;border-radius:99px;font-size:13px;transition:.18s}
.chip:hover{border-color:var(--line2);transform:translateY(-2px)}
.av{width:26px;height:26px;border-radius:50%;display:grid;place-items:center;font-size:12px;font-weight:800;color:#000;background:var(--c)}
.stats{display:grid;grid-template-columns:repeat(4,1fr);gap:13px;margin-bottom:20px}
.stat{position:relative;overflow:hidden;background:linear-gradient(180deg,#0c0c11,#07070a);border:1px solid var(--line);border-radius:15px;padding:16px;animation:rise .55s both}
.stat::before{content:'';position:absolute;top:0;left:0;right:0;height:2px}
.s1::before{background:linear-gradient(90deg,var(--mint),#22d3ee)}.s2::before{background:linear-gradient(90deg,var(--blue),var(--violet))}
.s3::before{background:linear-gradient(90deg,var(--amber),#fb923c)}.s4::before{background:linear-gradient(90deg,var(--red),var(--violet))}
.stat span{display:block;font-size:10px;letter-spacing:.17em;text-transform:uppercase;color:var(--dim)}
.stat b{display:block;margin:8px 0 3px;font-size:25px;font-weight:800}
.stat em{font-style:normal;font-size:11px;color:var(--dim)}
.s1 b{color:var(--mint)}.s2 b{color:var(--blue)}.s3 b{color:var(--amber)}.s4 b{color:var(--red)}
.stat:nth-child(2){animation-delay:.06s}.stat:nth-child(3){animation-delay:.12s}.stat:nth-child(4){animation-delay:.18s}
.err{border:1px solid rgba(255,59,92,.45);background:rgba(255,59,92,.1);color:#ffb3c0;border-radius:12px;padding:12px 16px;margin-bottom:16px;font-size:14px;animation:rise .35s both}
.card{background:linear-gradient(180deg,#0b0b10,#060609);border:1px solid var(--line);border-radius:17px;padding:20px;margin-bottom:18px;box-shadow:0 22px 54px rgba(0,0,0,.6);animation:rise .55s both;transition:border-color .2s}
.card:hover{border-color:var(--line2)}
.chead{display:flex;align-items:center;gap:10px;margin-bottom:16px;flex-wrap:wrap}
.chead i{width:10px;height:10px;border-radius:3px;background:var(--c);box-shadow:0 0 13px var(--c)}
.chead h2{font-size:16px;font-weight:700}
.hint{margin-left:auto;font-size:11px;color:var(--dim)}
.frow{display:flex;gap:11px;flex-wrap:wrap;align-items:flex-end}
.f{display:flex;flex-direction:column;gap:6px}
.f span{font-size:10px;letter-spacing:.16em;text-transform:uppercase;color:var(--dim)}
.grow{flex:1 1 250px}.sum{flex:0 1 140px}.who{flex:0 1 180px}
input,select{width:100%;background:#0e0e14;border:1px solid var(--line2);color:var(--text);padding:11px 13px;border-radius:10px;font-size:14px;font-family:inherit;outline:none;transition:.18s}
input::placeholder{color:#4a4a58}
input:focus,select:focus{border-color:var(--mint);box-shadow:0 0 0 3px rgba(0,229,160,.14)}
select{appearance:none;cursor:pointer;padding-right:32px;background-image:url('data:image/svg+xml,%3Csvg xmlns=%22http://www.w3.org/2000/svg%22 width=%2212%22 height=%228%22%3E%3Cpath d=%22M1 1l5 5 5-5%22 stroke=%22%238b8b99%22 stroke-width=%221.6%22 fill=%22none%22/%3E%3C/svg%3E');background-repeat:no-repeat;background-position:right 12px center}
option{background:#0e0e14}
.submit{display:inline-flex;align-items:center;gap:8px;background:linear-gradient(135deg,var(--mint),var(--blue));color:#000;border:0;padding:12px 22px;border-radius:10px;font-size:14px;font-weight:800;font-family:inherit;cursor:pointer;transition:.18s}
.submit span{transition:transform .2s}
.submit:hover{transform:translateY(-2px);box-shadow:0 12px 30px rgba(61,123,255,.32)}
.submit:hover span{transform:translateX(4px)}
.cols{display:grid;grid-template-columns:1fr 1fr;gap:18px}
.brow{padding:10px 0;border-bottom:1px solid #131319}
.brow:last-child{border-bottom:0}
.btop{display:flex;justify-content:space-between;align-items:center;gap:12px;margin-bottom:8px}
.bname{display:flex;align-items:center;gap:9px;font-size:14px;font-weight:600}
.pin{width:8px;height:8px;border-radius:50%;background:var(--c);box-shadow:0 0 10px var(--c);flex:none}
.bval{font-size:13px;font-weight:700;white-space:nowrap}
.pos{color:var(--mint)}.neg{color:var(--red)}.flat{color:var(--dim)}
.track{height:7px;border-radius:99px;background:#121219;overflow:hidden}
.fill{height:100%;border-radius:99px;transition:width .5s cubic-bezier(.2,.8,.2,1)}
.fill.pos{background:linear-gradient(90deg,#00e5a0,#22d3ee)}
.fill.neg{background:linear-gradient(90deg,#ff3b5c,#a855f7)}
.fill.flat{background:#26262f}
.trow{display:flex;align-items:center;gap:12px;background:#0a0a10;border:1px solid var(--line);border-left:2px solid var(--red);border-radius:11px;padding:12px 14px;margin-bottom:9px;font-size:14px;transition:.2s}
.trow:hover{border-left-color:var(--mint);transform:translateX(3px);background:#0d0d14}
.num{font-size:11px;font-weight:800;color:var(--dim);width:20px}
.from{font-weight:700;color:var(--red)}.to{font-weight:700;color:var(--mint)}
.arrow{display:flex;align-items:center;gap:6px;color:var(--dim);flex:1}
.arrow i{flex:1;height:1px;background:linear-gradient(90deg,rgba(255,59,92,.5),rgba(0,229,160,.5))}
.tsum{font-weight:800;white-space:nowrap}
.note{margin-top:13px;font-size:12px;color:var(--dim);line-height:1.7}
.note b{color:var(--mint)}
.tw{overflow-x:auto}
table{width:100%;border-collapse:collapse;min-width:560px}
th{text-align:left;padding:0 9px 10px;font-size:10px;letter-spacing:.16em;text-transform:uppercase;color:var(--dim);font-weight:500;border-bottom:1px solid var(--line2)}
th.r,td.r{text-align:right}
td{padding:12px 9px;font-size:14px;border-bottom:1px solid #101017}
tbody tr{transition:background .16s}
tbody tr:hover{background:#0c0c12}
tbody tr:last-child td{border-bottom:0}
.ttl{display:flex;align-items:center;gap:10px;font-weight:600}
.amt{font-weight:800;font-variant-numeric:tabular-nums}
.dt{color:var(--dim);font-size:12.5px;font-variant-numeric:tabular-nums}
.tfoot{display:flex;justify-content:space-between;gap:12px;flex-wrap:wrap;margin-top:14px;padding-top:13px;border-top:1px solid var(--line);font-size:12.5px;color:var(--dim)}
.tfoot b{color:var(--text)}
.empty{padding:24px 0;text-align:center;color:var(--dim);font-size:14px}
.empty.good{color:var(--mint)}
footer{display:flex;justify-content:space-between;gap:12px;flex-wrap:wrap;padding:24px 4px 0;border-top:1px solid var(--line);margin-top:22px;font-size:12px;color:var(--dim)}
.zero{color:var(--mint)}
@keyframes rise{from{opacity:0;transform:translateY(15px)}to{opacity:1;transform:none}}
:focus-visible{outline:2px solid var(--mint);outline-offset:2px}
::-webkit-scrollbar{width:11px;height:11px}
::-webkit-scrollbar-track{background:#06060a}
::-webkit-scrollbar-thumb{background:linear-gradient(180deg,#00e5a0,#3d7bff);border-radius:99px;border:3px solid #06060a}
::-webkit-scrollbar-thumb:hover{background:linear-gradient(180deg,#22d3ee,#a855f7)}
*{scrollbar-width:thin;scrollbar-color:#1f6f5c #06060a}
@media(max-width:900px){.stats{grid-template-columns:repeat(2,1fr)}.cols{grid-template-columns:1fr}.links{display:none}}
@media(max-width:560px){main{padding:88px 14px 42px}.stat b{font-size:21px}.card{padding:16px}.grow,.sum,.who{flex:1 1 100%}.submit{width:100%;justify-content:center}.hint{display:none}.navin{padding:0 14px}.trow{flex-wrap:wrap;gap:8px}.arrow{flex:0 0 auto}.tsum{margin-left:auto}}
@media(prefers-reduced-motion:reduce){*{animation:none!important;transition:none!important}html{scroll-behavior:auto}}
@media(prefers-reduced-motion:reduce){*{animation:none!important;transition:none!important}html{scroll-behavior:auto}}
";
}