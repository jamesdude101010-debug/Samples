export default {server:{proxy:{'/api':{target:'http://localhost:'+(process.env.PORT??8000),ws:true}}}};
