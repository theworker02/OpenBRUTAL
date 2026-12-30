use openbrutal::{physics, Script};
fn main() -> Result<(), String> {
    let args: Vec<_> = std::env::args().skip(1).collect();
    if args.len() < 2 {
        return Err("expected --script or --scene and a script".into());
    }
    let source = std::fs::read_to_string(&args[1]).map_err(|e| e.to_string())?;
    let script = Script::compile(&source)?;
    match args[0].as_str() {
        "--scene" if args.len() == 4 => {
            let image = physics::render(&script, args[2].parse().map_err(|_| "invalid ticks")?)?;
            std::fs::write(&args[3], image).map_err(|e| e.to_string())?;
        }
        "--script" => {
            let values = args[2..]
                .iter()
                .map(|v| v.parse().map_err(|_| "invalid number"))
                .collect::<Result<Vec<f64>, _>>()?;
            println!("{}", script.run(&values)?);
        }
        _ => return Err("expected --script PATH [inputs...] or --scene PATH TICKS OUTPUT".into()),
    }
    Ok(())
}
