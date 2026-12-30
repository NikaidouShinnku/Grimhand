import sys,os,re,hashlib,glob
T=open('/home/claude/nikaidoushinnku/grimhand/Assets/The Grimhands Asset/card/common_card_atk.png.meta').read()
def meta(p,mip=1,filt=1,border=(0,0,0,0),comp=0,ppu=100):
    g=hashlib.md5(('gh012art'+os.path.relpath(p,'/home/claude/nikaidoushinnku/grimhand/Assets')).encode()).hexdigest()
    t=re.sub(r'guid: \w+','guid: '+g,T,count=1)
    t=re.sub(r'  internalIDToNameTable:.*?  externalObjects',"  internalIDToNameTable: []\n  externalObjects",t,flags=re.S)
    t=t.replace('enableMipMap: 0',f'enableMipMap: {mip}').replace('filterMode: 1',f'filterMode: {filt}').replace('spriteMode: 2','spriteMode: 1').replace('spriteMeshType: 1','spriteMeshType: 0').replace('textureCompression: 1',f'textureCompression: {comp}').replace('spritePixelsToUnits: 100',f'spritePixelsToUnits: {ppu}').replace('spriteBorder: {x: 0, y: 0, z: 0, w: 0}','spriteBorder: {x: %d, y: %d, z: %d, w: %d}'%border)
    t=re.sub(r'    sprites:\n.*?    outline: \[\]\n    customData','    sprites: []\n    outline: []\n    customData',t,flags=re.S)
    t=re.sub(r'    nameFileIdTable:\n.*?  mipmapLimitGroupName','    nameFileIdTable: {}\n  mipmapLimitGroupName',t,flags=re.S)
    sid=hashlib.md5(('sp'+p).encode()).hexdigest()[:16]+'0800000000000000'
    t=t.replace('    spriteID: \n    internalID: 0',f'    spriteID: {sid}\n    internalID: 0')
    open(p+'.meta','w').write(t)
if __name__=='__main__':
    for p in glob.glob(sys.argv[1]+'/*.png'): meta(p)
