using Brutal.GlfwApi;
using Brutal.Numerics;

static partial class Checks
{
    static void WindowContract()
    {
        Throws<InvalidOperationException>(Glfw.PollEvents);
        if (Environment.GetEnvironmentVariable("OPENBRUTAL_REQUIRE_WSI")!="1") return;
        for (int pass=0;pass<2;pass++)
        {
            if (!Glfw.Init())
            {
                Glfw.GetError(out var message);
                throw new Exception(message);
            }
            try
            {
                Glfw.WindowHint(GlfwWindowHint.ClientApi,0);
                var info=new GlfwWindow.CreateInfo {Title="Desktop contract",Size=new int2(160,90),Visible=false};
                using (var window=Glfw.CreateWindow(info))
                {
                    window.OnKey+=(sender,key,_,_,_)=>{ if (key==GlfwKey.Escape) sender.ShouldClose=true; };
                    Throws<InvalidOperationException>(()=>Glfw.CreateWindow(info));
                    Glfw.PollEvents();
                    Require(!window.ShouldClose,"initial close flag");
                    window.ShouldClose=true;
                    Require(window.ShouldClose,"close flag");
                }
                using var next=Glfw.CreateWindow(info);
                Require(!next.ShouldClose,"reopen");
            }
            finally { Glfw.Terminate(); }
        }
        Console.WriteLine("GLFW initialization, polling, close and reopen passed.");
    }
}
