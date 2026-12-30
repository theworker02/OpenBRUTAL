-- IDs start at zero. Slot values hold the next free ID only while free.
local Pool={}
Pool.__index=Pool
function Pool.new(capacity,grow)
  local self=setmetatable({grow=grow~=false},Pool)
  self:clear()
  self:set_capacity(capacity or 0)
  return self
end
function Pool:clear()
  self.slots,self.head={},-1
end
function Pool:set_capacity(n)
  assert(math.type(n)=="integer" and n>=#self.slots and n<=0x7fffffff,"invalid capacity")
  self.capacity=n
end
function Pool:try_add()
  local id=self.head
  if id>=0 then
    self.head=self.slots[id+1].value
  else
    id=#self.slots
    if id==self.capacity then
      if not self.grow or id==0x7fffffff then return nil end
      self.capacity=math.min(0x7fffffff,math.max(4,id*2))
    end
  end
  self.slots[id+1]={value=-1,free=false}
  return id
end
function Pool:add()
  return assert(self:try_add(),"pool full")
end
local function slot(self,id)
  assert(math.type(id)=="integer","invalid index")
  return assert(self.slots[id+1],"invalid index")
end
function Pool:get(id) return slot(self,id).value end
function Pool:is_free(id) return slot(self,id).free end
function Pool:set(id,value)
  local s=slot(self,id)
  assert(not s.free,"protected link")
  assert(math.type(value)=="integer" and value>=-2147483648 and value<=2147483647,"invalid value")
  s.value=value
end
function Pool:remove(id)
  local s=slot(self,id)
  assert(not s.free,"duplicate release")
  s.free,s.value,self.head=true,self.head,id
end
return Pool
