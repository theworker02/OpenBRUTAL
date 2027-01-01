#include "audio.hpp"
#include "loopback.hpp"
#include "openbrutal.hpp"
#include "snapshot.hpp"
#include <cstdlib>
#include <fstream>
#include <iostream>
using namespace openbrutal;
std::string read_file(const std::string &path) {
  std::ifstream in(path);
  if (!in)
    throw std::runtime_error("cannot open " + path);
  return {std::istreambuf_iterator<char>(in), {}};
}
void write_file(const std::string &path, const std::string &bytes) {
  std::ofstream out;
  out.exceptions(std::ios::badbit | std::ios::failbit);
  out.open(path, std::ios::binary);
  out << bytes;
  out.close();
}
int main(int argc, char **argv) try {
  bool video = argc > 1 && std::string(argv[argc - 1]) == "--video";
  bool render =
      video || (argc > 1 && std::string(argv[argc - 1]) == "--render");
  if (render)
    --argc;
  size_t used = 0;
  int selected = argc == 1 ? 192 : std::stoi(argv[1], &used);
  if (argc > 2 || (argc == 2 && argv[1][used]) || selected < 1 ||
      selected > 300)
    throw std::invalid_argument("expected frame 1..300");
  Script script(read_file("pulse/pulse.obr"));
  std::array sessions{script.session(), script.session(), script.session()};
  Loopback link;
  ImpactMix mix(300);
  auto source = read_file("pulse/pulse.glsl");
  std::string log, motion;
  int previous[3] = {};
  bool down[3] = {};
  for (int tick = 1; tick <= 300; ++tick) {
    Snapshot frame{static_cast<std::uint64_t>(tick), {}};
    for (int i = 0; i < 3; ++i) {
      float y =
          static_cast<float>(sessions[i].step({tick == 1 ? 2.0 + 2 * i : 0.0}));
      frame.poses.push_back({i, {float(i - 1), y, 0}});
    }
    auto packet = encode(frame);
    auto bytes = link.exchange(packet);
    auto received = decode(bytes);
    if (packet != bytes || frame.tick != received.tick ||
        received.poses.size() != 3)
      throw std::runtime_error("unexpected frame");
    log += bytes;
    for (int i = 0; i < 3; ++i) {
      int height = static_cast<int>(received.poses[i].position[1] * 1024);
      if (down[i] && height > previous[i])
        mix.hit(tick - 1, i);
      if (height != previous[i])
        down[i] = height < previous[i];
      previous[i] = height;
    }
    if (tick % 2 == 0 || tick == selected) {

      auto heights = std::to_string(previous[0]) + "," +
                     std::to_string(previous[1]) + "," +
                     std::to_string(previous[2]);
      heights = "vec3(" + heights + ")";
      if (tick % 2 == 0) {
        if (!motion.empty())
          motion += ",\n";
        motion += heights;
      }
      if (tick == selected) {
        auto shader = source;
        shader.replace(shader.find("@HEIGHTS@"), 9, heights);
        write_file("pulse.hook", shader);
      }
    }
  }
  source.replace(source.find("@HEIGHTS@"), 9, motion);
  write_file("pulse-motion.hook", source);
  write_file("pulse.wav", mix.wave());
  write_file("pulse.obq", log);
  std::cout << "300 UDP snapshots, " << mix.hits() << " impacts, frame "
            << selected << std::endl;
  if (video &&
      std::system("ffmpeg -hide_banner -loglevel error -init_hw_device "
                  "vulkan=vk -filter_hw_device vk -f lavfi -i "
                  "color=black:s=960x540:r=60:d=2.5 -i pulse.wav -vf "
                  "format=rgba,libplacebo=custom_shader_path=pulse-motion.hook:"
                  "format=rgba -c:v libx264 -pix_fmt yuv420p -crf 16 -c:a aac "
                  "-movflags +faststart -y pulse.mp4") != 0)
    throw std::runtime_error("Vulkan video failed");
  if (!video && render &&
      std::system(
          "ffmpeg -hide_banner -loglevel error -init_hw_device vulkan=vk "
          "-filter_hw_device vk -f lavfi -i color=black:s=960x540 -vf "
          "format=rgba,libplacebo=custom_shader_path=pulse.hook:format=rgba "
          "-frames:v 1 -update 1 -y pulse.png") != 0)
    throw std::runtime_error("Vulkan frame failed");
  return 0;
} catch (const std::exception &e) {
  std::cerr << e.what() << std::endl;
  return 1;
}
