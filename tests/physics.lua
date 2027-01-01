local physics=require("physics")
local compile=require("openbrutal").compile
local function read(path)
  local f=assert(io.open(path,"rb"))
  local data=f:read("a"); f:close()
  return data
end
local drive=compile(read("samples/photon.obr"))
assert(physics.render(drive,360)==read("preview.svg"))
assert(not pcall(physics.render,drive,3601))
local bodies={{x=200,y=200,vx=100,vy=0},{x=259,y=200,vx=-100,vy=0}}
physics.step(bodies,compile("input i; input t; return 0;"),0)
assert(math.abs(bodies[1].vx+92)<1e-8 and math.abs(bodies[2].vx-92)<1e-8)
print("Collision and shared replay passed")
local t,x,y=physics.sweep(-10,0,20,0,2)
assert(t==0.4 and x==-1 and y==0)
assert(physics.sweep(1,0,-5,0,2)==0)
assert(not physics.sweep(1,0,2,0,2) and not physics.sweep(-10,2,20,0,2))
assert(not physics.sweep(-5,0,1,0,2) and not physics.sweep(1,0,0,0,2))
assert(not pcall(physics.sweep,0,0,1,0,0))
