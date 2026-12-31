import type { ReactNode } from 'react';
import {
  Arm,
  Beam,
  Blueprint,
  COLORS,
  Cable,
  Disc,
  FrontTorso,
  Grip,
  Leg,
  Lever,
  Mirrored,
  Motion,
  Muscle,
  Pad,
  Pivot,
  Pulley,
  Roller,
  Stack,
  Torso,
} from './illustrations/primitives';

/**
 * Código visual: gris = estructura, oscuro = almohadillas, cian = agarres,
 * poleas y carga, verde = dirección del movimiento, rojo = músculo que trabaja.
 *
 * El orden de las piezas es el de profundidad: primero lo más alejado.
 */
const ILLUSTRATIONS: Record<string, ReactNode> = {
  // Perfil: palancas que bajan desde un eje superior hasta el pecho.
  'press-pecho': (
    <>
      <Stack x={16} />
      <Beam d="M52 22H132M82 22V160M70 160H176M116 130V160" />
      <Pad d="M94 62L98 114" width={12} />
      <Pad d="M102 128H140" width={12} />
      <Torso head={[113, 49]} shoulder={[110, 73]} hip={[114, 112]} />
      <Leg from={[114, 112]} to={[154, 152]} />
      <Lever d="M132 24L152 58V82" width={6} />
      <Pivot at={[132, 24]} r={7} />
      <Grip d="M152 74V96" width={6} />
      <Arm from={[108, 74]} to={[151, 85]} mid={[126, 92]} />
      <Muscle from={[117, 66]} to={[121, 82]} width={9} />
      <Motion from={[168, 85]} to={[214, 85]} />
    </>
  ),
  // Frente: almohadillas verticales para los antebrazos colgando de dos ejes.
  'peck-deck': (
    <>
      <Stack x={92} top={10} width={56} />
      <Beam d="M58 20H182M84 160H156" width={7} />
      <Pad d="M120 58V112" width={34} />
      <Pad d="M102 126H138" width={13} />
      <Beam d="M120 134V158" />
      <FrontTorso shoulderY={72} hipY={112} />
      <Mirrored>
        <Leg from={[128, 118]} mid={[143, 128]} to={[144, 153]} toe={[0.5, 1]} />
        <Muscle from={[122, 78]} to={[137, 75]} width={13} />
        <Lever d="M178 20V84" width={6} />
        <Pivot at={[178, 20]} r={7} />
        <Pad d="M174 48V84" width={13} />
        <Arm from={[137, 73]} mid={[165, 80]} to={[167, 50]} />
        <Motion from={[196, 96]} via={[184, 126]} to={[156, 112]} />
      </Mirrored>
    </>
  ),
  // Frente: dos torres separadas con cables cruzando desde arriba.
  'cruce-poleas': (
    <>
      <Beam d="M42 12H198" width={7} />
      <Grip d="M92 22H148" width={4} />
      <Beam d="M96 12V22M144 12V22" width={3} />
      <Mirrored>
        <Stack x={196} top={10} width={34} />
        <Beam d="M196 28H188" />
        <Leg from={[127, 98]} to={[136, 153]} mid={[133, 126]} toe={[0.6, 1]} />
      </Mirrored>
      <FrontTorso shoulderY={56} hipY={96} />
      <Mirrored>
        <Muscle from={[122, 62]} to={[137, 59]} width={13} />
        <Arm from={[137, 57]} mid={[156, 72]} to={[150, 94]} />
        <Cable d="M184 34L153 91" />
        <Pulley at={[184, 28]} />
        <Grip d="M143 94L156 98" />
        <Motion from={[166, 104]} via={[156, 126]} to={[132, 116]} />
      </Mirrored>
    </>
  ),
  // De espaldas: barra ancha arriba, torre al fondo y muslos bajo los rodillos.
  'jalon-pecho': (
    <>
      <Stack x={90} top={8} width={60} />
      <Pulley at={[120, 18]} r={8} />
      <Cable d="M120 26V38" />
      <Beam d="M84 160H156M120 130V160" />
      <Pad d="M88 116H152" width={13} />
      <Mirrored>
        <Leg from={[128, 118]} mid={[142, 126]} to={[142, 153]} toe={[0.3, -1]} />
      </Mirrored>
      <FrontTorso shoulderY={82} hipY={116} />
      <Mirrored>
        <Muscle from={[134, 86]} to={[125, 112]} width={11} />
      </Mirrored>
      <Pad d="M100 130H140" width={13} />
      <Lever d="M54 54L76 42H164L186 54" width={5} />
      <Mirrored>
        <Grip d="M168 44L186 54" width={6} />
        <Arm from={[137, 82]} mid={[160, 73]} to={[173, 48]} />
        <Motion from={[204, 54]} to={[204, 104]} />
      </Mirrored>
    </>
  ),
  // Perfil: pecho apoyado en una almohadilla vertical y agarres delante.
  'remo-maquina': (
    <>
      <Stack x={184} />
      <Beam d="M184 154H56M84 134V154M106 104V154M56 154V160M150 154V160" />
      <Lever d="M156 150L150 104L136 84" width={6} />
      <Pivot at={[156, 150]} r={6} />
      <Cable d="M154 128L184 128" />
      <Leg from={[82, 114]} to={[126, 146]} far />
      <Pad d="M66 129H100" width={12} />
      <Torso head={[93, 49]} shoulder={[88, 73]} hip={[82, 113]} />
      <Pad d="M106 70V106" width={12} />
      <Leg from={[82, 114]} to={[122, 146]} />
      <Muscle from={[82, 76]} to={[79, 102]} width={10} />
      <Grip d="M133 76L138 96" width={6} />
      <Arm from={[88, 73]} to={[124, 88]} mid={[97, 95]} />
      <Grip d="M124 88H136" width={5} />
      <Motion from={[168, 54]} to={[122, 54]} />
    </>
  ),
  // Perfil: banco largo y bajo, reposapiés y cable horizontal.
  'remo-polea-baja': (
    <>
      <Stack x={188} />
      <Beam d="M30 142H188M42 142V160M142 142V160" />
      <Pad d="M32 130H98" width={12} />
      <Lever d="M136 142L148 100" width={9} />
      <Torso head={[66, 51]} shoulder={[62, 75]} hip={[64, 115]} />
      <Leg from={[64, 115]} to={[128, 116]} toe={[0.27, -1]} />
      <Muscle from={[57, 78]} to={[58, 104]} width={10} />
      <Beam d="M176 92H188" />
      <Cable d="M104 92H174" />
      <Pulley at={[174, 96]} />
      <Grip d="M94 84L104 92L94 100" width={5} />
      <Arm from={[62, 75]} to={[93, 93]} mid={[70, 97]} />
      <Motion from={[162, 66]} to={[112, 66]} />
    </>
  ),
  // Perfil: carro con discos sobre rieles a 45 grados y plataforma para los pies.
  'prensa-piernas': (
    <>
      <Beam d="M210 34V160M28 160H214M46 134V160M160 84V160" />
      <Beam d="M84 160L210 34" width={8} />
      <Lever d="M148 96L186 58" width={13} />
      <Lever d="M104 60L148 104" width={9} />
      <Disc at={[170, 72]} r={25} />
      <Pad d="M30 98L64 134" width={13} />
      <Pad d="M70 144L94 150" width={13} />
      <Leg from={[80, 130]} to={[114, 87]} toe={[-1, -1]} far />
      <Torso head={[36, 80]} shoulder={[52, 98]} hip={[78, 129]} />
      <Grip d="M88 140L104 130" width={6} />
      <Leg from={[80, 130]} to={[118, 91]} toe={[-1, -1]} />
      <Muscle from={[80, 118]} to={[84, 97]} width={10} />
      <Arm from={[52, 98]} to={[92, 136]} mid={[64, 118]} />
      <Motion from={[126, 48]} to={[158, 16]} />
    </>
  ),
  // Perfil: sentado, rodillo delante de los tobillos.
  'extension-cuadriceps': (
    <>
      <Stack x={16} />
      <Beam d="M52 152H140M84 60V152M124 128V152M70 152V160M140 152V160" />
      <Pad d="M88 58L92 110" width={12} />
      <Pad d="M94 124H128" width={13} />
      <Torso head={[108, 45]} shoulder={[104, 69]} hip={[108, 108]} />
      <Leg from={[108, 108]} mid={[142, 110]} to={[170, 129]} toe={[0.6, -0.8]} />
      <Muscle from={[112, 104]} to={[138, 106]} width={10} />
      <Lever d="M138 118L164 142L170 118" width={5} />
      <Pivot at={[138, 118]} r={8} />
      <Roller at={[172, 115]} r={9} />
      <Grip d="M108 122V136" width={5} />
      <Arm from={[104, 69]} to={[108, 116]} mid={[98, 93]} />
      <Motion from={[190, 140]} via={[214, 108]} to={[194, 76]} />
    </>
  ),
  // Perfil: tumbado boca abajo, rodillo detrás de los tobillos.
  'curl-femoral': (
    <>
      <Stack x={196} />
      <Beam d="M50 152H196M72 122V152M136 120V152M50 152V160M176 152V160" />
      <Pad d="M52 116L104 108L146 116" width={13} />
      <Torso head={[44, 90]} shoulder={[66, 97]} hip={[105, 90]} />
      <Leg from={[105, 90]} mid={[139, 96]} to={[156, 67]} toe={[0.86, 0.5]} flip />
      <Muscle from={[110, 84]} to={[136, 90]} width={9} />
      <Lever d="M146 108L166 78L146 62" width={5} />
      <Pivot at={[146, 108]} r={8} />
      <Roller at={[142, 60]} r={9} />
      <Grip d="M60 134H76" width={5} />
      <Beam d="M72 122V134" width={4} />
      <Arm from={[66, 97]} to={[68, 132]} mid={[54, 115]} />
      <Motion from={[184, 82]} via={[178, 38]} to={[134, 32]} />
    </>
  ),
  // Perfil: respaldo que se desliza por rieles inclinados, hombreras y plataforma.
  'sentadilla-hack': (
    <>
      <Beam d="M50 20V160M40 160H214" />
      <Beam d="M50 20L130 160" width={8} />
      <Beam d="M158 160L204 134" width={11} />
      <Lever d="M70 72L88 104" width={13} />
      <Pad d="M88 62L114 107" width={13} />
      <Leg from={[126, 101]} to={[176, 134]} toe={[0.86, -0.5]} far />
      <Torso head={[98, 43]} shoulder={[106, 66]} hip={[126, 101]} />
      <Leg from={[126, 101]} to={[168, 138]} toe={[0.86, -0.5]} />
      <Muscle from={[132, 96]} to={[156, 98]} width={10} />
      <Pad d="M94 57L110 49" width={9} />
      <Disc at={[72, 98]} r={22} />
      <Grip d="M116 50L126 66" width={5} />
      <Arm from={[106, 66]} to={[122, 60]} mid={[120, 82]} />
      <Motion from={[190, 92]} to={[166, 50]} />
    </>
  ),
  // Perfil: de pie sobre un escalón con hombreras; talones elevados.
  'elevacion-gemelos': (
    <>
      <Stack x={34} />
      <Beam d="M70 20H92M92 20V160M80 160H176" />
      <Lever d="M92 62L124 40" width={6} />
      <Lever d="M92 84L122 62" width={4} />
      <Pivot at={[92, 62]} r={6} />
      <Beam d="M140 155H166" width={11} />
      <Torso head={[134, 24]} shoulder={[131, 48]} hip={[130, 84]} />
      <Leg from={[130, 84]} mid={[133, 114]} to={[131, 139]} toe={[0.86, 0.5]} />
      <Muscle from={[129, 114]} to={[128, 132]} width={9} />
      <Pad d="M118 38H140" width={10} />
      <Grip d="M146 34V54" width={5} />
      <Arm from={[131, 50]} to={[145, 46]} mid={[143, 70]} />
      <Motion from={[190, 140]} to={[190, 92]} />
    </>
  ),
  // Frente: agarres a la altura de los hombros que suben.
  'press-hombros': (
    <>
      <Stack x={92} top={10} width={56} />
      <Beam d="M84 160H156" width={7} />
      <Pad d="M120 58V112" width={34} />
      <Pad d="M102 126H138" width={13} />
      <Beam d="M120 134V158" />
      <FrontTorso shoulderY={74} hipY={114} />
      <Mirrored>
        <Leg from={[128, 119]} mid={[143, 128]} to={[144, 153]} toe={[0.5, 1]} />
        <Beam d="M150 112H182V160" />
        <Lever d="M182 112V50H166" width={6} />
        <Pivot at={[182, 112]} r={7} />
        <Grip d="M148 50H172" width={6} />
        <Arm from={[138, 75]} mid={[158, 88]} to={[158, 53]} />
        <Muscle from={[133, 71]} to={[144, 78]} width={12} />
        <Motion from={[206, 82]} to={[206, 32]} />
      </Mirrored>
    </>
  ),
  // Frente: almohadillas sobre los codos que giran hacia fuera y arriba.
  'elevaciones-laterales': (
    <>
      <Stack x={92} top={10} width={56} />
      <Beam d="M84 160H156" width={7} />
      <Pad d="M120 58V112" width={34} />
      <Pad d="M102 126H138" width={13} />
      <Beam d="M120 134V158M92 62H148" />
      <FrontTorso shoulderY={74} hipY={114} />
      <Mirrored>
        <Leg from={[128, 119]} mid={[143, 128]} to={[144, 153]} toe={[0.5, 1]} />
        <Lever d="M150 62H166L182 90" width={6} />
        <Pivot at={[152, 62]} r={6} />
        <Arm from={[138, 75]} mid={[160, 90]} to={[150, 108]} />
        <Muscle from={[133, 71]} to={[146, 80]} width={12} />
        <Pad d="M160 76L180 98" width={13} />
        <Grip d="M144 109H160" width={5} />
        <Motion from={[192, 112]} via={[216, 88]} to={[204, 50]} />
      </Mirrored>
    </>
  ),
  // Perfil: pupitre inclinado para los brazos y barra con discos.
  'banco-biceps': (
    <>
      <Beam d="M50 160H172M76 134V160M126 116V160M146 118V160M146 118H126" />
      <Pad d="M56 130H94" width={13} />
      <Leg from={[74, 114]} to={[112, 152]} far />
      <Torso head={[93, 46]} shoulder={[86, 70]} hip={[74, 113]} />
      <Pad d="M102 88L140 124" width={14} />
      <Leg from={[74, 114]} to={[106, 152]} />
      <Arm from={[86, 70]} mid={[112, 86]} to={[134, 66]} />
      <Muscle from={[91, 69]} to={[109, 80]} width={10} />
      <Disc at={[138, 63]} r={22} />
      <Grip d="M133 63H143" width={6} />
      <Motion from={[176, 98]} via={[190, 50]} to={[154, 28]} />
    </>
  ),
  // Perfil: de pie, cable desde una polea a ras de suelo.
  'curl-polea': (
    <>
      <Stack x={186} />
      <Beam d="M172 160H186M172 18V160M172 18H186" />
      <Leg from={[86, 88]} to={[96, 153]} mid={[94, 120]} far />
      <Arm from={[88, 49]} to={[122, 66]} mid={[96, 71]} far />
      <Torso head={[92, 25]} shoulder={[88, 49]} hip={[86, 88]} />
      <Leg from={[86, 88]} to={[82, 153]} mid={[87, 121]} />
      <Cable d="M121 68L160 146" />
      <Pulley at={[164, 150]} />
      <Grip d="M112 58L128 72" width={6} />
      <Arm from={[88, 49]} to={[116, 62]} mid={[91, 73]} />
      <Muscle from={[93, 53]} to={[94, 69]} width={7} />
      <Motion from={[144, 74]} via={[146, 36]} to={[112, 32]} />
    </>
  ),
  // Perfil: de pie, cable desde una polea alta y barra hacia abajo.
  'polea-triceps': (
    <>
      <Stack x={182} top={10} />
      <Beam d="M182 14H120M168 14V160M156 160H182" />
      <Leg from={[82, 88]} to={[96, 153]} mid={[92, 120]} far />
      <Arm from={[88, 49]} to={[122, 82]} mid={[94, 73]} far />
      <Torso head={[94, 25]} shoulder={[88, 49]} hip={[82, 88]} />
      <Leg from={[82, 88]} to={[78, 153]} mid={[84, 121]} />
      <Cable d="M121 24V74" />
      <Pulley at={[126, 20]} r={8} />
      <Grip d="M108 82L121 74L134 82" width={6} />
      <Arm from={[88, 49]} to={[112, 81]} mid={[88, 73]} />
      <Muscle from={[84, 52]} to={[84, 70]} width={7} />
      <Motion from={[121, 96]} to={[121, 140]} />
    </>
  ),
  // Perfil: de rodillas sobre la plataforma, manos en barras paralelas.
  'fondos-asistidos': (
    <>
      <Stack x={34} top={10} />
      <Beam d="M70 14H92M92 14V160M80 160H178M92 14H132" />
      <Grip d="M126 14H146" width={5} />
      <Lever d="M92 150H156" width={6} />
      <Pivot at={[92, 150]} r={6} />
      <Pad d="M106 144H156" width={12} />
      <Leg from={[126, 96]} mid={[134, 128]} to={[104, 131]} toe={[-0.3, 1]} />
      <Torso head={[134, 33]} shoulder={[128, 57]} hip={[126, 96]} />
      <Beam d="M92 92H122" />
      <Grip d="M118 92H156" width={6} />
      <Arm from={[128, 57]} to={[138, 89]} mid={[111, 73]} />
      <Muscle from={[121, 57]} to={[109, 69]} width={7} />
      <Motion from={[190, 112]} to={[190, 56]} />
    </>
  ),
  // Perfil: sentado, tronco flexionado empujando la almohadilla superior.
  'crunch-maquina': (
    <>
      <Stack x={16} />
      <Beam d="M52 152H172M82 96V152M116 130V152M70 152V160M172 152V160" />
      <Pad d="M92 92L98 116" width={12} />
      <Pad d="M102 128H138" width={13} />
      <Lever d="M82 96L88 42L112 30L142 44" width={6} />
      <Pivot at={[82, 96]} r={7} />
      <Beam d="M160 152V138" width={4} />
      <Leg from={[112, 112]} to={[148, 144]} />
      <Torso head={[135, 58]} shoulder={[122, 77]} hip={[112, 112]} />
      <Pad d="M104 56L110 76" width={12} />
      <Lever d="M100 36L105 56" width={4} />
      <Muscle from={[128, 84]} to={[121, 107]} width={8} />
      <Roller at={[161, 136]} r={8} />
      <Grip d="M140 42L152 54" width={6} />
      <Arm from={[122, 77]} to={[147, 50]} mid={[145, 75]} />
      <Motion from={[166, 34]} via={[202, 50]} to={[190, 98]} />
    </>
  ),
  // Perfil: suspendido sobre los antebrazos, piernas al frente.
  'elevacion-piernas': (
    <>
      <Beam d="M66 14V160M44 160H150M66 126L48 160M66 98H108" width={7} />
      <Beam d="M66 14H104" />
      <Grip d="M98 14H116" width={5} />
      <Pad d="M80 44V96" width={13} />
      <Torso head={[100, 31]} shoulder={[96, 55]} hip={[98, 98]} />
      <Leg from={[98, 98]} mid={[132, 98]} to={[164, 90]} toe={[0.24, -1]} />
      <Muscle from={[101, 74]} to={[102, 95]} width={8} />
      <Pad d="M116 86H130" width={9} />
      <Grip d="M132 62V84" width={6} />
      <Arm from={[96, 55]} to={[131, 73]} mid={[112, 76]} />
      <Motion from={[158, 144]} via={[204, 134]} to={[204, 84]} />
    </>
  ),
  // Perfil: banda, carenado del motor, consola y barandilla.
  'cinta-correr': (
    <>
      <Beam d="M180 146L196 58" width={8} />
      <Leg from={[92, 84]} mid={[88, 116]} to={[60, 124]} toe={[0.4, 1]} far />
      <Arm from={[102, 47]} mid={[118, 65]} to={[138, 54]} far />
      <Torso head={[112, 24]} shoulder={[102, 47]} hip={[92, 84]} />
      <Leg from={[92, 84]} mid={[122, 100]} to={[116, 132]} toe={[1, 0.05]} />
      <Muscle from={[98, 82]} to={[118, 94]} width={10} />
      <Arm from={[102, 47]} mid={[84, 62]} to={[96, 80]} />
      <Beam d="M36 150H196" width={13} />
      <path d="M36 146H170" stroke={COLORS.pad} strokeWidth={6} />
      <Pivot at={[36, 150]} r={6} />
      <path d="M160 156V144Q178 132 204 142V156Z" fill={COLORS.frameLight} stroke="#334155" strokeWidth={2} />
      <Beam d="M46 160H58M182 160H194" width={4} />
      <Grip d="M150 76H188" width={6} />
      <Pad d="M186 44L206 58" width={13} />
      <path d="M185 42L199 52" stroke={COLORS.accent} strokeWidth={4} />
      <Motion from={[146, 171]} to={[84, 171]} />
    </>
  ),
  // Perfil: volante, pedales largos y manillares móviles.
  eliptica: (
    <>
      <Beam d="M28 160H214M174 150V44" width={7} />
      <Lever d="M40 146L180 116" width={5} />
      <Lever d="M168 78L180 116" width={5} />
      <Lever d="M168 78L142 40" width={5} />
      <Grip d="M150 50L140 36" width={6} />
      <Leg from={[96, 78]} to={[92, 126]} far />
      <Arm from={[102, 41]} to={[143, 41]} far />
      <path d="M150 156Q148 108 186 104Q218 108 216 156Z" fill={COLORS.frameLight} stroke="#334155" strokeWidth={2} />
      <Disc at={[184, 132]} r={22} />
      <Torso head={[108, 18]} shoulder={[102, 41]} hip={[96, 78]} />
      <Lever d="M40 152L172 142" width={6} />
      <Lever d="M168 78L172 142" width={6} />
      <Lever d="M168 78L160 42" width={6} />
      <Pivot at={[168, 78]} r={6} />
      <Pad d="M100 142L128 140" width={6} />
      <Leg from={[96, 78]} to={[108, 132]} />
      <Muscle from={[103, 82]} to={[118, 100]} width={9} />
      <Grip d="M163 54L159 38" width={6} />
      <Arm from={[102, 41]} to={[161, 49]} mid={[124, 62]} />
      <Roller at={[40, 152]} r={7} />
      <Pad d="M176 32L190 44" width={11} />
      <Motion from={[46, 122]} via={[56, 92]} to={[86, 104]} />
    </>
  ),
  // Perfil: sillín, bielas con pedales y volante delantero.
  'bicicleta-estatica': (
    <>
      <Beam d="M52 160H206M70 160L88 134M196 160L180 134" width={7} />
      <Beam d="M94 84L104 134M158 128L166 54" width={7} />
      <path d="M78 134Q84 116 112 118L150 104Q196 92 204 124Q206 146 188 150H92Q76 148 78 134Z" fill={COLORS.frameLight} stroke="#334155" strokeWidth={2} />
      <Disc at={[176, 126]} r={20} />
      <Leg from={[94, 66]} to={[104, 112]} far />
      <Torso head={[124, 25]} shoulder={[114, 46]} hip={[94, 68]} />
      <Pad d="M76 82H106" width={9} />
      <Pivot at={[118, 132]} r={9} />
      <Lever d="M104 120L132 144" width={5} />
      <Leg from={[94, 68]} to={[128, 134]} mid={[125, 93]} />
      <Grip d="M122 145H144" width={5} />
      <Muscle from={[101, 70]} to={[120, 86]} width={10} />
      <Grip d="M166 60H146" width={6} />
      <Pad d="M168 40L182 52" width={11} />
      <Arm from={[114, 46]} to={[148, 58]} />
      <Motion from={[60, 108]} via={[48, 134]} to={[66, 152]} />
    </>
  ),
  // Perfil: riel largo, asiento deslizante, volante enjaulado y cadena.
  'remo-ergometro': (
    <>
      <Beam d="M20 142H166M30 142V160M22 160H38M160 142L172 160M150 160H214" width={7} />
      <Beam d="M176 92L160 52" width={4} />
      <Pad d="M150 44L166 54" width={11} />
      <circle cx={190} cy={120} r={34} fill={COLORS.frameLight} stroke="#334155" strokeWidth={2} />
      <Disc at={[190, 120]} r={27} />
      <Lever d="M128 142L146 112" width={8} />
      <Pad d="M50 130H80" width={10} />
      <Pivot at={[56, 140]} r={4} />
      <Pivot at={[74, 140]} r={4} />
      <Torso head={[56, 55]} shoulder={[56, 79]} hip={[66, 116]} />
      <Leg from={[66, 116]} to={[126, 122]} toe={[0.5, -0.86]} />
      <Muscle from={[51, 82]} to={[56, 105]} width={10} />
      <Cable d="M96 92L164 104" />
      <Grip d="M94 82V102" width={6} />
      <Arm from={[56, 79]} to={[92, 92]} />
      <Motion from={[140, 74]} to={[92, 68]} />
    </>
  ),
};

/** Máquinas creadas por el usuario que todavía no tienen foto. */
const GENERIC: ReactNode = (
  <>
    <Stack x={44} />
    <Beam d="M80 18H164M124 134V160M96 160H180" />
    <Pad d="M108 72L112 116" width={13} />
    <Pad d="M116 130H152" width={13} />
    <Cable d="M164 28V74" />
    <Pulley at={[164, 22]} />
    <Grip d="M150 82L164 74L178 82" width={6} />
    <Motion from={[202, 52]} to={[202, 102]} />
  </>
);

export const hasIllustration = (machineId: string): boolean =>
  Object.hasOwn(ILLUSTRATIONS, machineId);

interface MachineIllustrationProps {
  machineId: string;
  className?: string;
}

/** Decorativa: el nombre de la máquina siempre debe aparecer como texto junto a ella. */
export function MachineIllustration({ machineId, className }: MachineIllustrationProps) {
  return (
    <svg viewBox="0 0 240 180" className={className} aria-hidden="true">
      <Blueprint>{hasIllustration(machineId) ? ILLUSTRATIONS[machineId] : GENERIC}</Blueprint>
    </svg>
  );
}
