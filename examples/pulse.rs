use openbrutal::{
    audio::ImpactMix,
    snapshot::{decode, encode, Pose},
    Script,
};
use std::{fs, net::UdpSocket, time::Duration};

fn main() -> Result<(), Box<dyn std::error::Error>> {
    let mut args: Vec<_> = std::env::args().skip(1).collect();
    let video = args.last().is_some_and(|s| s == "--video");
    let render = video || args.last().is_some_and(|s| s == "--render");
    if render {
        args.pop();
    }
    if args.len() > 1 {
        return Err("expected [frame] [--render or --video]".into());
    }
    let frame = args.pop().unwrap_or_else(|| "192".into()).parse::<u64>()?;
    if !(1..=300).contains(&frame) {
        return Err("expected frame 1..300".into());
    }
    let source = fs::read_to_string("pulse/pulse.obr")?;
    let script = Script::compile(&source)?;
    let mut sessions = [script.session(), script.session(), script.session()];
    let tx = UdpSocket::bind("127.0.0.1:0")?;
    let rx = UdpSocket::bind("127.0.0.1:0")?;
    tx.connect(rx.local_addr()?)?;
    rx.connect(tx.local_addr()?)?;
    rx.set_read_timeout(Some(Duration::from_secs(2)))?;
    let mut mix = ImpactMix::new(300);
    let mut log = vec![];
    let mut motion = vec![];
    let mut previous = [0; 3];
    let mut down = [false; 3];
    let mut buffer = [0; 753];
    for tick in 1..=300 {
        let mut poses = Vec::with_capacity(3);
        for (i, s) in sessions.iter_mut().enumerate() {
            let y = s.step(&[if tick == 1 { (2 * i + 2) as f64 } else { 0. }])?;
            poses.push(Pose {
                id: i as i32,
                position: [i as f32 - 1., y as f32, 0.],
            });
        }
        let packet = encode(tick, &poses)?;
        tx.send(&packet)?;
        let count = rx.recv(&mut buffer)?;
        let received = &buffer[..count];
        let (t, values) = decode(received)?;
        if t != tick || values.len() != 3 || received != packet {
            return Err("unexpected frame".into());
        }
        log.extend_from_slice(received);
        for (i, p) in values.iter().enumerate() {
            let height = (p.position[1] * 1024.) as i32;
            if down[i] && height > previous[i] {
                mix.hit(tick as usize - 1, p.id);
            }
            if height != previous[i] {
                down[i] = height < previous[i];
            }
            previous[i] = height;
        }
        let heights = format!("vec3({})", previous.map(|v| v.to_string()).join(","));
        if tick % 2 == 0 {
            motion.push(heights.clone());
        }
        if tick == frame {
            let shader = fs::read_to_string("pulse/pulse.glsl")?.replace("\r\n", "\n");
            fs::write("pulse.hook", shader.replace("@HEIGHTS@", &heights))?;
        }
    }
    let shader = fs::read_to_string("pulse/pulse.glsl")?.replace("\r\n", "\n");
    fs::write(
        "pulse-motion.hook",
        shader.replace("@HEIGHTS@", &motion.join(",\n")),
    )?;
    fs::write("pulse.obq", log)?;
    fs::write("pulse.wav", mix.wave())?;
    println!("300 UDP snapshots, {} impacts, frame {}", mix.hits(), frame);
    if render {
        let flags = if video {
            "-hide_banner -loglevel error -init_hw_device vulkan=vk -filter_hw_device vk -f lavfi -i color=black:s=960x540:r=60:d=2.5 -i pulse.wav -vf format=rgba,libplacebo=custom_shader_path=pulse-motion.hook:format=rgba -c:v libx264 -pix_fmt yuv420p -crf 16 -c:a aac -movflags +faststart -y pulse.mp4"
        } else {
            "-hide_banner -loglevel error -init_hw_device vulkan=vk -filter_hw_device vk -f lavfi -i color=black:s=960x540 -vf format=rgba,libplacebo=custom_shader_path=pulse.hook:format=rgba -frames:v 1 -update 1 -y pulse.png"
        };
        if !std::process::Command::new("ffmpeg")
            .args(flags.split_whitespace())
            .status()?
            .success()
        {
            return Err("Vulkan frame failed".into());
        }
    }
    Ok(())
}
