local obr=require("openbrutal")
local function run()
  assert((arg[1]=="--script" or arg[1]=="--scene") and arg[2],"expected --script or --scene and a script")
  local file=assert(io.open(arg[2],"r"))
  local evaluate=obr.compile(file:read("a"))
  file:close()
  if arg[1]=="--scene" then
    assert(#arg==4,"expected ticks and SVG path")
    local svg=require("physics").render(evaluate,assert(tonumber(arg[3])))
    local out=assert(io.open(arg[4],"wb")); assert(out:write(svg)); assert(out:close())
    return
  end
  local inputs={}
  for i=3,#arg do inputs[i-2]=assert(tonumber(arg[i]),"invalid input") end
  print(("%.17g"):format(evaluate(inputs)))
end
local ok,err=pcall(run)
if not ok then io.stderr:write(err,"\n"); os.exit(1) end
