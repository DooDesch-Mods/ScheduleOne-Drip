from PIL import Image,ImageDraw,ImageFont
from pathlib import Path
import math, random
out=Path(__file__).parent
random.seed(47)
ink='#110e25'; cream='#fff4d8'; pink='#ff1264'; mint='#48ffcd'; violet='#6531d9'
im=Image.new('RGB',(1400,1024),ink)
d=ImageDraw.Draw(im)
def dot(x,y,r,c):
    d.ellipse((x-r,y-r,x+r,y+r),fill=c)
def star(x,y,r,c):
    d.polygon([(x+math.cos(a*math.pi/4)*r*(.24 if a%2 else .75),y+math.sin(a*math.pi/4)*r*(.24 if a%2 else 1)) for a in range(8)],c)
def text(x,y,s,size,c,edge=0):
    d.text((x,y),s,font=ImageFont.truetype('C:/Windows/Fonts/impact.ttf',size),anchor='mm',fill=c,stroke_width=edge,stroke_fill=ink)
for x in range(-400,1800,90):
    d.polygon([(x,0),(x+50,0),(x-530,1024),(x-550,1024)],'#211948')
for n in range(95):
    x=random.randrange(1400); y=random.randrange(1024)
    dot(x,y,random.randrange(1,8),random.choice([pink,violet,mint]))
for i in range(48):
    x=random.randrange(340,1050)
    y=random.randrange(240,670)
    r=random.randrange(12,65)
    dot(x,y,r,violet)
    if i%3==0:
        end=y+random.randrange(80,290)
        d.line((x,y,x,end),violet,12)
        dot(x,end,7,violet)
for x,y,s in [(390,160,52),(980,100,35),(335,750,39),(1030,720,55),(915,828,25),(481,855,33)]:
    star(x,y,s,mint)
# The grinning ink drop and split crown are drawn at print resolution.
for off,c in [(14,ink),(7,cream),(0,pink)]:
    dot(700,300,150+off,c)
    d.polygon([(550-off,290),(568-off,72-off),(664,151-off),(738,30-off),(765,151-off),(865+off,97-off),(850+off,301)],c)
for x,y in [(560,42),(768,25),(875,68)]: dot(x,y,12,pink)
for x,y in [(631,255),(762,232)]:
    dot(x,y,51,ink)
    star(x,y,39,cream)
d.arc((601,222,808,376),12,168,ink,23)
d.line((720,339,730,373),ink,11)
d.arc((578,175,820,420),154,187,cream,10)
for x,y in [(571,556),(768,598),(855,523),(529,613)]:
    d.line((x,y,x,y+165),pink,15)
    dot(x,y+165,10,pink)
# Brush lettering with stepped shadow.
word=Image.new('RGBA',(650,350))
g=ImageDraw.Draw(word)
font=ImageFont.truetype('C:/Windows/Fonts/impact.ttf',246)
for y,c,w,outline in [(183,mint,24,mint),(172,ink,23,ink),(158,cream,14,ink)]:
    g.text((325,y),'DRIP',font=font,fill=c,stroke_width=w,stroke_fill=outline,anchor='mm')
word=word.transform(word.size,Image.Transform.AFFINE,(1,.19,-35,0,1,0),Image.Resampling.BICUBIC).rotate(10,Image.Resampling.BICUBIC,expand=True)
im.paste(word,(700-word.width//2,547-word.height//2),word)
d.polygon([(424,771),(853,677),(980,700),(716,725)],pink)
text(700,839,'HYLAND POINT',48,cream,4)
text(700,903,'400 ML',34,mint,3)
for x in (167,1233):
    text(x,356,'DRIP',100,cream,7)
    text(x,439,'SPRAY PAINT',36,mint,3)
    star(x,214,78,pink)
    for i in range(26):
        a=random.randint(1,6)
        d.rectangle((x-91+i*7,534,x-91+i*7+a,631),cream)
    text(x,679,'HP  /  400',32,cream)
for y in (8,990):
    for x in range(0,1400,40): d.polygon([(x,y),(x+22,y),(x+8,y+24),(x-14,y+24)],pink)
im.save(out/'Wrap.png')
im.resize((350,256),Image.Resampling.LANCZOS).save(out/'print.png')
