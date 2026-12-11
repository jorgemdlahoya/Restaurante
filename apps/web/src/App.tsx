import { createBrowserRouter, Navigate, type RouteObject, RouterProvider } from 'react-router';
import { PaginaNoEncontrada } from './componentes/PaginaNoEncontrada';
import { DisponibilidadPagina } from './disponibilidad/DisponibilidadPagina';
import { ImpresorasPagina } from './impresoras/ImpresorasPagina';
import { CategoriasPagina } from './menu/CategoriasPagina';
import { GruposModificadoresPagina } from './menu/GruposModificadoresPagina';
import { ModificadoresPlatilloPagina } from './menu/ModificadoresPlatilloPagina';
import { OpcionesPagina } from './menu/OpcionesPagina';
import { PlatillosPagina } from './menu/PlatillosPagina';
import { VariantesPagina } from './menu/VariantesPagina';
import { LoginPlataforma } from './plataforma/LoginPlataforma';
import { RestaurantesPagina } from './plataforma/RestaurantesPagina';
import { AvisoPrivacidadPagina } from './publico/AvisoPrivacidadPagina';
import { DirectorioPagina } from './publico/DirectorioPagina';
import { ConfirmarPedidoPagina } from './publico/ConfirmarPedidoPagina';
import { PedidoPagina } from './publico/PedidoPagina';
import { SucursalPublicaPagina } from './publico/SucursalPublicaPagina';
import { DisenoRestaurante } from './restaurante/DisenoRestaurante';
import { InicioRestaurante } from './restaurante/InicioRestaurante';
import { LoginRestaurante } from './restaurante/LoginRestaurante';
import { RutaProtegida } from './rutas/RutaProtegida';
import { DetalleSucursalPagina } from './sucursales/DetalleSucursalPagina';
import { ElegirSucursalPagina } from './sucursales/ElegirSucursalPagina';
import { SucursalesPagina } from './sucursales/SucursalesPagina';
import { TableroCajaPagina } from './tablero/TableroCajaPagina';
import { TableroCocinaPagina } from './tablero/TableroCocinaPagina';
import { UsuariosPagina } from './usuarios/UsuariosPagina';

export const rutas: RouteObject[] = [
  { path: '/', element: <Navigate replace to="/plataforma/login" /> },
  { path: '/plataforma/login', element: <LoginPlataforma /> },
  {
    path: '/plataforma/restaurantes',
    element: (
      <RutaProtegida roles={['administrador_plataforma']}>
        <RestaurantesPagina />
      </RutaProtegida>
    ),
  },
  {
    path: '/r/:slug',
    element: <DisenoRestaurante />,
    children: [
      { index: true, element: <DirectorioPagina /> },
      { path: 's/:sucursal', element: <SucursalPublicaPagina /> },
      { path: 's/:sucursal/pedido', element: <PedidoPagina /> },
      { path: 's/:sucursal/pedido/:pedido/confirmar', element: <ConfirmarPedidoPagina /> },
      { path: 'aviso-de-privacidad', element: <AvisoPrivacidadPagina /> },
      { path: 'login', element: <LoginRestaurante /> },
      { path: 'inicio', element: <InicioRestaurante /> },
      { path: 'elegir-sucursal', element: <ElegirSucursalPagina /> },
      { path: 'sucursales', element: <SucursalesPagina /> },
      { path: 'sucursales/:sucursal', element: <DetalleSucursalPagina /> },
      { path: 'usuarios', element: <UsuariosPagina /> },
      { path: 'menu/categorias', element: <CategoriasPagina /> },
      { path: 'menu/modificadores', element: <GruposModificadoresPagina /> },
      { path: 'menu/modificadores/:grupoId/opciones', element: <OpcionesPagina /> },
      { path: 'disponibilidad', element: <DisponibilidadPagina /> },
      { path: 'impresoras', element: <ImpresorasPagina /> },
      { path: 'tablero/cocina', element: <TableroCocinaPagina /> },
      { path: 'tablero/caja', element: <TableroCajaPagina /> },
      { path: 'menu/platillos/:platilloId/modificadores', element: <ModificadoresPlatilloPagina /> },
      { path: 'menu/categorias/:categoriaId/platillos', element: <PlatillosPagina /> },
      { path: 'menu/platillos/:platilloId/variantes', element: <VariantesPagina /> },
      { path: '*', element: <PaginaNoEncontrada /> },
    ],
  },
  { path: '*', element: <PaginaNoEncontrada /> },
];

const enrutador = createBrowserRouter(rutas);

export function App() {
  return <RouterProvider router={enrutador} />;
}
