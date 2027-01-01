-- Equal-mass disks. One simulation tick is 1/120 second.
local M={}
local palette={"#22f7d3","#ff7948","#a17cff"}
function M.start()
  return {{x=180,y=159,vx=228,vy=98},{x=780,y=191,vx=-238,vy=68},{x=450,y=414,vx=40,vy=-93}}
end

local function wall(x,v,lo,hi)
  if x<lo then return lo,math.abs(v)*0.94 end
  if x>hi then return hi,-math.abs(v)*0.94 end
  return x,v
end

function M.step(bodies,drive,tick)
  for i,b in ipairs(bodies) do
    local force=drive({i-1,tick/120})
    b.vx=b.vx+math.max(-4,math.min(4,force))
    b.x,b.y=b.x+b.vx/120,b.y+b.vy/120
  end
  for i,a in ipairs(bodies) do
    for j=i+1,#bodies do
      local b=bodies[j]
      local x,y=b.x-a.x,b.y-a.y
      local d=math.sqrt(x*x+y*y)
      if d<60 then
        if d==0 then x,y=1,0 else x,y=x/d,y/d end
        local p=(60-d)/2
        local impulse=-0.96*math.min(0,(b.vx-a.vx)*x+(b.vy-a.vy)*y)
        a.x,a.y=a.x-p*x,a.y-p*y
        b.x,b.y=b.x+p*x,b.y+p*y
        a.vx,a.vy=a.vx-impulse*x,a.vy-impulse*y
        b.vx,b.vy=b.vx+impulse*x,b.vy+impulse*y
      end
    end
  end
  for _,b in ipairs(bodies) do
    b.x,b.vx=wall(b.x,b.vx,62,898)
    b.y,b.vy=wall(b.y,b.vy,94,466)
  end
end

function M.render(drive,ticks)
  assert(ticks>=0 and ticks<=3600 and ticks%1==0,"tick range")
  local f=assert(io.open("scene.svg.in","rb"))
  local out={(f:read("a"):gsub("%s+$",""))}; f:close()
  local bodies=M.start()
  for tick=0,ticks-1 do
    if tick%3==0 then
      for i,b in ipairs(bodies) do
        out[#out+1]=('<circle cx="%d" cy="%d" r="3" fill="%s" opacity=".45"/>'):format(
          math.floor(b.x+0.5),math.floor(b.y+0.5),palette[i])
      end
    end
    M.step(bodies,drive,tick)
  end
  for i,b in ipairs(bodies) do
    out[#out+1]=('<g transform="translate(%d %d)"><use href="#sphere" fill="%s"/><use href="#sphere" fill="url(#ball)"/></g>'):format(
      math.floor(b.x+0.5),math.floor(b.y+0.5),palette[i])
  end
  out[#out+1]="</svg>"
  return table.concat(out,"\n").."\n",bodies
end
-- Relative position, relative displacement and combined radius.
function M.sweep(x,y,u,v,radius)
  x,y,u,v,radius=x+0.0,y+0.0,u+0.0,v+0.0,radius+0.0
  local a,b,c=u*u+v*v,x*u+y*v,x*x+y*y-radius*radius
  local det=b*b-a*c
  assert(radius>0 and math.abs(det)<math.huge,"invalid sweep")
  if b>=0 or det<=0 then return nil end
  local t=c<=0 and 0 or c/(-b+math.sqrt(det))
  if t>1 then return nil end
  local nx,ny=x+t*u,y+t*v
  local len=math.sqrt(nx*nx+ny*ny)
  if len>0 then return t,nx/len,ny/len end
end
return M
