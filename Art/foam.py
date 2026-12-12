from PIL import Image,ImageDraw
from pathlib import Path
import random as r
r.seed(424)
im=Image.new("RGB",(1024,1024),"#ffbf22")
d=ImageDraw.Draw(im)
for _ in range(60000):
    x,y=r.randrange(1024),r.randrange(1024)
    d.point((x,y),r.choice(["#ffc643","#ffdf55","#ef9c14"]))
for _ in range(1300):
    x,y=r.randrange(14,1010),r.randrange(14,1010)
    a=r.randint(2,10)
    b=r.randint(2,a)
    d.ellipse((x-a,y-b,x+a,y+b+2),"#ffe382")
    d.ellipse((x-a,y-b,x+a,y+b),r.choice(["#e17b0b","#e78909","#ee9a12"]))
    d.arc((x-a,y-b,x+a,y+b),180,340,"#bd6004",width=2)
im.save(Path(__file__).with_name("Foam.png"))
