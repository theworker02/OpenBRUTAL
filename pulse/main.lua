-- Run from the repository root with Lua 5.4 and LuaSocket.
local socket=require("socket")
local wire=require("snapshot")
local script=require("openbrutal")
local audio=require("audio")
local function read(path)
  local f=assert(io.open(path,"rb"))
  local s=f:read("a"); f:close()
  return (s:gsub("\r\n","\n"))
end
local function save(path,data)
  local f=assert(io.open(path,"wb"))
  assert(f:write(data)); assert(f:close())
end
local video=arg[#arg]=="--video"
local render=arg[#arg]=="--render" or video
if render then table.remove(arg) end
assert(#arg<=1,"expected [frame] [--render or --video]")
local frame=assert(tonumber(arg[1] or "192"))
assert(frame%1==0 and frame>=1 and frame<=300,"frame must be 1..300")
local source=read("pulse/pulse.obr")
local bodies={script.session(source),script.session(source),script.session(source)}
local sender <close> = setmetatable({}, {__close=function(t) if t.sock then t.sock:close() end end})
local receiver <close> = setmetatable({},getmetatable(sender))
sender.sock=assert(socket.udp4())
receiver.sock=assert(socket.udp4())
local tx,rx=sender.sock,receiver.sock
assert(tx:setsockname("127.0.0.1",0))
assert(rx:setsockname("127.0.0.1",0))
local _,a=tx:getsockname()
local _,b=rx:getsockname()
assert(tx:setpeername("127.0.0.1",b))
assert(rx:setpeername("127.0.0.1",a))
assert(rx:settimeout(2))
local samples=audio.new(300)
local motion={}
local previous,down,log={0,0,0},{},{}
for tick=1,300 do
  local poses={}
  for i,session in ipairs(bodies) do
    poses[i]={id=i-1,x=i-2,y=session:step({tick==1 and i*2 or 0}),z=0}
  end
  local packet=wire.encode(tick,poses)
  assert(tx:send(packet)==#packet)
  local received=assert(rx:receive(753))
  local t,decoded=wire.decode(received)
  assert(received==packet and tick==t and #decoded==3,"unexpected frame")
  log[tick]=received
  for i,p in ipairs(decoded) do
    assert(p.id==i-1)
    local height=assert(math.tointeger(p.y*1024))
    if down[i] and height>previous[i] then samples:hit(tick-1,i-1) end
    if height~=previous[i] then down[i]=height<previous[i] end
    previous[i]=height
  end
  local sample="vec3("..table.concat(previous,",")..")"
  if tick%2==0 then motion[#motion+1]=sample end
  if tick==frame then
    save("pulse.hook",read("pulse/pulse.glsl"):gsub("@HEIGHTS@",sample))
  end
end
save("pulse-motion.hook",read("pulse/pulse.glsl"):gsub("@HEIGHTS@",table.concat(motion,",\n")))
save("pulse.obq",table.concat(log))
save("pulse.wav",samples:wave())
print(("300 UDP snapshots, %d impacts, frame %d"):format(samples.hits,frame))
if video then assert(os.execute("ffmpeg -hide_banner -loglevel error -init_hw_device vulkan=vk -filter_hw_device vk -f lavfi -i color=black:s=960x540:r=60:d=2.5 -i pulse.wav -vf format=rgba,libplacebo=custom_shader_path=pulse-motion.hook:format=rgba -c:v libx264 -pix_fmt yuv420p -crf 16 -c:a aac -movflags +faststart -y pulse.mp4"))
elseif render then assert(os.execute("ffmpeg -hide_banner -loglevel error -init_hw_device vulkan=vk -filter_hw_device vk -f lavfi -i color=black:s=960x540 -vf format=rgba,libplacebo=custom_shader_path=pulse.hook:format=rgba -frames:v 1 -update 1 -y pulse.png")) end
