using Brutal.Concurrency.Jobs;
using Brutal.Localization;
using Brutal.Logging;
using Brutal.Maths;
using Brutal.Strings;
using Microsoft.Extensions.Logging;
using static Brutal.Logging.DefaultCategory;

static partial class Checks
{
    sealed class Work(Action action) : IJob { public void Run() => action(); }

    static void Services()
    {
        var text=new String8("naïve🌙");
        Require(text.Length==10 && Unicode.GetRuneCount(text.AsSpan())==6 && text.StartsWith("na"u8),"UTF-8");
        Throws<System.Text.DecoderFallbackException>(()=>Unicode.GetRuneCount([255]));
        var writer=new StringBuilder<byte>();
        writer.Append(text.AsSpan());
        writer.Append($" {7:D2}");
        Require(writer.ToString()=="naïve🌙 07","byte and string append");
        var message=LStrings.Create("score","{PLAYER} {TOTAL}");
        Require(message.Format("Lee",9)=="Lee 9","fallback");
        LStrings.SetLocalizedStringProvider((LString _,[System.Diagnostics.CodeAnalysis.NotNullWhen(true)] out string? result)=>{ result="{TOTAL}: {PLAYER}"; return true; });
        try { Require(message.Format("Lee",9)=="9: Lee","reordered translation"); }
        finally { LStrings.SetLocalizedStringProvider(null); }

        var generator=new Random(53);
        for (int i=0;i<500;i++)
        {
            var point=generator.NextSinglePointInCircle(2);
            Require(point.X*point.X+point.Y*point.Y<=4.00001f,"circle");
            Require(generator.NextSinglePointInSphere(3).Length()<=3.00001f,"sphere");
            Require(Math.Abs(generator.NextSingleUnit3().Length()-1)<1e-5,"unit vector");
            Require(generator.NextSingle(-2,3) is >=-2 and <3,"half-open range");
        }

        var scheduler=new JobScheduler(1,"contracts");
        var order=new List<int>();
        scheduler.Queue(new Work(()=>order.Add(1)),1);
        scheduler.Queue(new Work(()=>order.Add(2)),4);
        scheduler.ExecuteJobs();
        Throws<InvalidOperationException>(()=>scheduler.ExecuteJobs());
        scheduler.Wait();
        Require(order.SequenceEqual([2,1]),"cost order");
        scheduler.Queue(new Work(()=>throw new FormatException()),1);
        scheduler.ExecuteJobs();
        Throws<FormatException>(scheduler.Wait);
        scheduler.Queue(new Work(()=>order.Add(3)),1);
        scheduler.ExecuteJobs();
        scheduler.Wait();
        Require(order.Count==3,"reuse after failure");

        var observed=new List<string>();
        LogSystem.Initialize(builder=>builder.AddProvider(new Capture(observed)));
        try
        {
            Log.Info("ready");
            LogCategory.Make("simulation").Error("bad {input}");
            Require(observed.SequenceEqual(["Log/Information/ready","simulation/Error/bad {input}"]),"logging");
        }
        finally { LogSystem.Shutdown(); }
        Console.WriteLine("Strings, localization, sampling, jobs and logging contracts passed.");
    }

    sealed class Capture(List<string> lines) : ILoggerProvider
    {
        public ILogger CreateLogger(string name) => new Sink(name,lines);
        public void Dispose() { }
    }
    sealed class Sink(string category,List<string> lines) : ILogger
    {
        public bool IsEnabled(LogLevel level) => true;
        public IDisposable? BeginScope<TState>(TState state) where TState:notnull => null;
        public void Log<TState>(LogLevel level,EventId id,TState state,Exception? error,Func<TState,Exception?,string> format)
            => lines.Add($"{category}/{level}/{format(state,error)}");
    }
}
