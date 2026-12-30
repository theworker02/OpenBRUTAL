using OpenBrutal.Scripting;

static partial class Checks
{
    static void Require(bool condition, string reason)
    {
        if (!condition) throw new Exception(reason);
    }

    static void Throws<T>(Action check) where T:Exception
    {
        try { check(); }
        catch (T) { return; }
        throw new Exception($"Expected {typeof(T).Name}");
    }

    static void Main()
    {
        double Run(string expression) => BrutalScript.Parse($"return {expression};").Run();
        Require(Run("lerp(1e16,1,1)")==1,"right endpoint");
        Require(Run("lerp(1e308,-1e308,0.5)")==0,"finite midpoint");
        Require(Run("lerp(1,4,2)")==7,"extrapolation");
        Require(Run("pingPong(-1,1e16)")==1 && Run("pingPong(1,1e16)")==1,"small phase");
        Require(!AfterglowContract.HasOptics("input channel; input time;"),"legacy motor");
        Require(AfterglowContract.HasOptics("# afterglow-v2\r\ninput channel;"),"optical contract");
        Require(AfterglowContract.HasOptics("# Velocity targets, ring target angle and indirect gain"),"unversioned optics");
        Throws<FormatException>(()=>AfterglowContract.HasOptics("# afterglow-v3"));
        Console.WriteLine("Numeric and Afterglow contracts passed.");
        Foundations();
        Services();
        WindowContract();
        NativeInterop();
        SdlContract();
        SdlMedia();
    }
}
