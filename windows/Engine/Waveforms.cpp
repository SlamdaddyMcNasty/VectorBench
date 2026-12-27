#include <algorithm>
#include <cmath>
#include <complex>
#include <cstdint>
#include <numbers>
#include <vector>

namespace {
using C=std::complex<double>;
constexpr double pi=std::numbers::pi;
constexpr int N=65536;
constexpr double tau=2*pi;
C osc(double phase){return std::polar(1.,tau*phase);}

// Analytic root raised cosine, with explicit removable singularities.
double rrc(double t,double a){
    if(std::abs(t)<1e-10)return 1+a*(4/pi-1);
    if(std::abs(std::abs(t)*4*a-1)<1e-8){
        const auto w=pi/(4*a);
        return a/std::sqrt(2.)*((1+2/pi)*std::sin(w)+(1-2/pi)*std::cos(w));
    }
    return (std::sin(pi*t*(1-a))+4*a*t*std::cos(pi*t*(1+a)))/(pi*t*(1-16*a*a*t*t));
}
void alphabet(std::vector<C>& data,int kind,uint32_t seed){
    auto rnd=[&](){ seed=1664525u*seed+1013904223u; return seed>>16; };
    int phase=0;
    for(auto& s:data){
        if(kind==2)s=osc((double(rnd()%4)+.5)/4);
        if(kind==10)s=double(rnd()%2)*2-1;
        if(kind==13||kind==14)s=double(rnd()%(kind==13?2:4));
        if(kind==15||kind==16){
            int k=kind==15?2:4;
            phase=(phase+int(rnd()%k))%k;
            s=osc(double(phase)/k);
        }
        if(kind==17||kind==18||kind==24){
            int k=kind==17?8:kind==18?16:32;
            s=osc(double(rnd()%k)/k);
        }
        if(kind==11||kind==12||kind==19||kind==25){
            int k=kind==11?4:kind==12?8:kind==19?16:32;
            double i=2*int(rnd()%k)-k+1;
            double q=2*int(rnd()%k)-k+1;
            s={i,q};
        }
    }
    if(kind==13||kind==14)data[0]=1;
}
void shape(std::vector<C>& z,int kind,int symbols,double alpha,uint32_t seed){
    std::vector<C> data(symbols);
    alphabet(data,kind,seed);
    for(int j=0;j<N;j++){
        auto t=double(j)*symbols/N;
        auto center=static_cast<int>(std::round(t));
        for(int k=center-8;k<=center+8;k++)
            z[j]+=data[(k+symbols*3)%symbols]*rrc(t-k,alpha);
    }
}
}

extern "C" __declspec(dllexport) int reference_symbols(int kind,int count,uint32_t seed,float* output) noexcept {
    if(!output||count<4||count>N/2)return -1;
    try{
        std::vector<C> data(count);
        alphabet(data,kind,seed);
        for(int i=0;i<count;i++){
            output[2*i]=static_cast<float>(data[i].real());
            output[2*i+1]=static_cast<float>(data[i].imag());
        }
        return 0;
    }catch(...){return -1;}
}

extern "C" __declspec(dllexport) int waveform(int kind,int rate,double offset,double peak,
    double baud,double alpha,double tone,double deviation,double depth,double span,
    int sweeps,uint32_t seed,double index,float* output) noexcept {
    if(!output||kind<0||kind>25||rate<8000000||rate>20000000||!(peak>0&&peak<=1)
        ||!(std::abs(offset)<rate*.5)||!(baud>0&&baud<=rate/2.)||!(alpha>0&&alpha<=1)
        ||!(tone>0&&tone<rate*.5)||!(deviation>0&&deviation<rate*.5)||!(index>=0&&index<=100)||!(depth>=0&&depth<=1)
        ||!(span>0&&span<rate)||sweeps<1||sweeps>4096||N%sweeps)return -1;
    try{
        double df=double(rate)/N;
        offset=std::nearbyint(offset/df)*df;
        tone=std::nearbyint(tone/df)*df;
        int symbols=static_cast<int>(std::nearbyint(baud/df));
        if(tone==0||symbols<4)return -1;
        bool fsk=kind>=20&&kind<=23;
        bool digital=kind==2||(kind>=10&&!fsk);
        if(fsk){
            symbols-=symbols%2;
            if(kind==22&&symbols<8)return -1;
            if(kind==23)deviation=symbols*df/4;
        }
        double edge=fsk?deviation+symbols*df:digital?symbols*df*(1+alpha)/2:
            kind==4?span/2:kind==3?deviation+tone:kind==6?(1+index)*tone:kind>=5?tone:0.;
        if(std::abs(offset)+edge>=.48*rate)return -2;
        std::vector<C> samples(N);
        if(digital)shape(samples,kind,symbols,alpha,seed);
        if(fsk){
            // Equal positive and negative dwell gives a continuous phase at table wrap.
            int levels=kind==21?4:kind==22?8:2;
            std::vector<double> tones(symbols),phase(symbols);
            for(int i=0;i<symbols;i+=2){
                tones[i]=deviation*(1+2*((i/2)%(levels/2)))/(levels-1);
                tones[i+1]=-tones[i];
            }
            for(int i=symbols-1;i>0;--i){
                seed=1664525u*seed+1013904223u;
                std::swap(tones[i],tones[(seed>>1)%(i+1)]);
            }
            double period=1/(symbols*df);
            for(int i=1;i<symbols;i++)phase[i]=phase[i-1]+tones[i-1]*period;
            for(int j=0;j<N;j++){
                double t=double(j)*symbols/N;
                int i=int(t);
                samples[j]=osc(phase[i]+tones[i]*(t-i)*period);
            }
        }
        double high=0;
        for(int j=0;j<N;j++){
            auto& z=samples[j];
            double t=double(j)/rate;
            double m=std::sin(tau*tone*t);
            switch(kind){
            case 0: z=0;break;
            case 1: z=1;break;
            case 3: z=std::polar(1.,deviation/tone*m);break;
            case 4:{
                double u=double(j*sweeps%N)/N;
                z=osc(.5*span*N/(rate*double(sweeps))*(u*u-u));break;
            }
            case 5: z=1+depth*m;break;
            case 6: z=std::polar(1.,index*m);break;
            case 7: z=m;break;
            case 8: z=osc(tone*t);break;
            case 9: z=osc(-tone*t);break;
            }
            z*=osc(offset*t);
            high=std::max(high,std::abs(z));
        }
        double scale=peak/(high>0?high:1.);
        for(int j=0;j<N;j++){
            output[2*j]=static_cast<float>(samples[j].real()*scale);
            output[2*j+1]=static_cast<float>(samples[j].imag()*scale);
        }
        return 0;
    }catch(...){return -3;}
}
